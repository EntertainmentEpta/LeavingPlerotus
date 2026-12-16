using System.Collections;
using UnityEngine;

/// <summary>
/// IA do Nexugo — gosma colonial de 4 massas (Mob Menor, início das runs).
/// • Persegue o jogador pelo NavMesh (Rigidbody + CalculatePath, como a Spider).
/// • Bote Elástico: comprime (telegrafia com marca no chão) → bote curto e reto com hitbox justa → recuperação.
/// • Divisão: ao cair para ~35% da vida (ou levar um golpe letal) o corpo some e nascem 4 fragmentos.
/// • Recebe cura dos fragmentos (NexugoColony) e pode nascer de uma fusão (reconstruído: sem drops).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(DummyHealth))]
public class Nexugo_AI : MonoBehaviour
{
    [Header("Ativação")]
    [Tooltip("Distância em que o Nexugo percebe o jogador e começa a perseguir.")]
    public float activationDistance = 18f;

    [Header("Movimento")]
    [Tooltip("Velocidade de perseguição.")]
    public float moveSpeed = 3.2f;
    [Tooltip("Velocidade de rotação ao virar para o alvo.")]
    public float rotationSpeed = 8f;

    [Header("Bote Elástico")]
    [Tooltip("Distância em que começa a preparar o bote.")]
    public float attackRange = 3.4f;
    [Tooltip("Tempo de compressão/telegrafia antes do bote (dá tempo de ler e desviar).")]
    public float windupDuration = 0.6f;
    [Tooltip("Fração do windup em que a direção do bote trava (0.65 = segue o jogador nos primeiros 65%).")]
    [Range(0f, 1f)] public float aimLockFraction = 0.65f;
    [Tooltip("Velocidade do bote.")]
    public float lungeSpeed = 11f;
    [Tooltip("Duração do bote (distância ≈ velocidade × duração).")]
    public float lungeDuration = 0.26f;
    [Tooltip("Raio da hitbox do bote, à frente do corpo.")]
    public float lungeHitRadius = 0.85f;
    [Tooltip("Dano do bote.")]
    public int lungeDamage = 8;
    [Tooltip("Pausa de recuperação depois do bote (janela para o jogador punir).")]
    public float recoveryDuration = 0.65f;
    [Tooltip("Tempo mínimo entre botes.")]
    public float attackCooldown = 1.8f;

    [Header("Divisão")]
    [Tooltip("Prefab do fragmento (exatamente 4 nascem na divisão).")]
    public GameObject fragmentPrefab;
    [Tooltip("Fração da vida máxima em que o Nexugo se divide.")]
    [Range(0.05f, 0.95f)] public float splitThreshold = 0.35f;
    [Tooltip("Força com que os fragmentos são lançados para fora.")]
    public float splitLaunchSpeed = 3f;

    [Header("Telegrafia")]
    public Color telegraphColor = new Color(0.25f, 0.95f, 1f, 0.55f);

    [Header("Áudio (opcional)")]
    public AudioClip[] attackSounds;
    public AudioClip[] hitSounds;
    public AudioClip[] splitSounds;
    [Range(0f, 1f)] public float sfxVolume = 0.7f;

    // ── Estado público (lido pelo NexugoProceduralAnimator) ──
    public bool IsActivated { get; private set; }
    public bool IsWindingUp { get; private set; }
    public float WindupProgress { get; private set; }
    public bool IsLunging { get; private set; }
    public bool IsRecovering { get; private set; }
    public bool IsReconstructed { get; private set; }
    public bool IsAlive => !hasSplit && health != null && health.CurrentHealth > 0;
    public DummyHealth Health => health;
    public float CurrentSpeed { get; private set; }

    private DummyHealth health;
    private Rigidbody rb;
    private AudioSource audioSource;
    private NexugoMotor motor;
    private NexugoProceduralAnimator anim;
    private Transform player;
    private float attackTimer;
    private bool hasSplit;
    private Coroutine attackRoutine;
    private LineRenderer telegraph;

    private void Awake()
    {
        health = GetComponent<DummyHealth>();
        rb = GetComponent<Rigidbody>();
        audioSource = GetComponent<AudioSource>();
        anim = GetComponentInChildren<NexugoProceduralAnimator>();
        motor = new NexugoMotor(transform, rb);
    }

    private void OnEnable() => NexugoColony.Register(this);

    private void OnDisable()
    {
        // Hit-stop do DummyHealth desliga este script por instantes: só limpa o ataque, não o registro
        CancelAttack();
    }

    private void OnDestroy() => NexugoColony.Unregister(this);

    private void Start()
    {
        rb.freezeRotation = true;
        if (GetComponent<NavMeshBoundaryConstraint>() == null)
            gameObject.AddComponent<NavMeshBoundaryConstraint>();

        health.onDamageTaken += OnDamageTaken;
        health.onDeathOverride = Split; // golpe letal também vira divisão
        attackTimer = Random.Range(0.3f, 0.9f);
        CreateTelegraph();
    }

    /// <summary>Chamado pelo NexugoColony quando o Nexugo nasce de uma fusão.</summary>
    public void MarkAsReconstructed()
    {
        IsReconstructed = true;
        IsActivated = true; // já nasce no meio do combate
        if (anim == null) anim = GetComponentInChildren<NexugoProceduralAnimator>();
        anim?.PlaySpawnPop();
    }

    /// <summary>Cura vinda de um fragmento (sem passar de 100%).</summary>
    public void ReceiveHeal(int amount)
    {
        if (!IsAlive) return;
        int before = health.CurrentHealth;
        health.SetHealth(Mathf.Min(health.maxHealth, health.CurrentHealth + amount));
        int healed = health.CurrentHealth - before;
        anim?.PlayHealPulse();

        // Feedback visível: barra aparece e número "+N" ciano sobe da cabeça
        health.ShowHealthBar();
        if (healed > 0 && health.floatingDamageTextPrefab != null)
        {
            GameObject txt = Instantiate(health.floatingDamageTextPrefab, transform.position + health.textOffset, Quaternion.identity);
            FloatingDamageText fdt = txt.GetComponent<FloatingDamageText>();
            if (fdt != null) fdt.SetCustomMessage("+" + healed, new Color(0.3f, 1f, 0.95f, 1f), 1.1f);
        }
    }

    /// <summary>Distância (plana) a partir do centro em que um fragmento já está "encostado" no corpo.</summary>
    public float BodyRadius
    {
        get
        {
            Collider c = GetComponent<Collider>();
            if (c == null) return 0.6f;
            Vector3 e = c.bounds.extents;
            return Mathf.Max(e.x, e.z);
        }
    }

    // ─────────────────────────── Loop ───────────────────────────

    private void Update()
    {
        if (!IsAlive) return;
        if (!FindPlayer()) return;
        if (attackTimer > 0f) attackTimer -= Time.deltaTime;

        if (!IsActivated)
        {
            if (NexugoMotor.FlatDistance(transform.position, player.position) <= activationDistance)
                Activate();
            return;
        }

        if (attackRoutine != null || health.IsStunned) return;

        motor.UpdatePath(player.position, Time.deltaTime);
        Vector3 dir = motor.GetSteerDirection(player.position);
        if (dir.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), rotationSpeed * Time.deltaTime);

        float dist = NexugoMotor.FlatDistance(transform.position, player.position);
        if (dist <= attackRange && attackTimer <= 0f)
            attackRoutine = StartCoroutine(DummyHealth.PauseAttackWhileStunned(this, ElasticLunge()));
    }

    private void FixedUpdate()
    {
        CurrentSpeed = rb != null ? new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude : 0f;
        if (!IsAlive || player == null || !IsActivated || attackRoutine != null) return;
        if (health.IsStunned) { motor.Stop(); return; }

        float dist = NexugoMotor.FlatDistance(transform.position, player.position);
        if (dist > attackRange * 0.8f)
            motor.Move(motor.GetSteerDirection(player.position), moveSpeed);
        else
            motor.Stop();
    }

    private bool FindPlayer()
    {
        if (player != null) return true;
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;
        return player != null;
    }

    private void Activate()
    {
        if (IsActivated) return;
        IsActivated = true;
        EnemyIdentity id = GetComponent<EnemyIdentity>();
        if (id != null && BestiarioManager.instancia != null) BestiarioManager.instancia.Registrar(id);
    }

    private void OnDamageTaken(int damage, GameObject attacker)
    {
        if (hasSplit) return;
        Activate();
        anim?.PlayHit();
        PlayRandom(hitSounds);

        // Divide ao chegar no limiar (o golpe letal é tratado pelo onDeathOverride)
        if (health.CurrentHealth > 0 && health.CurrentHealth <= Mathf.CeilToInt(health.maxHealth * splitThreshold))
        {
            // Conta como abate do Nexugo (o caminho letal já é contado pelo DummyHealth)
            RunStatsManager.Instance?.RecordEnemyKilled();
            Split();
        }
    }

    // ─────────────────────────── Bote Elástico ───────────────────────────

    private IEnumerator ElasticLunge()
    {
        attackTimer = attackCooldown;

        // 1) Compressão / telegrafia
        IsWindingUp = true;
        Vector3 lungeDir = NexugoMotor.FlatDirection(transform.position, player.position, transform.forward);
        float lockAt = windupDuration * aimLockFraction;
        float t = 0f;
        float lungeDistance = lungeSpeed * lungeDuration;

        while (t < windupDuration)
        {
            if (!IsAlive || player == null) { CancelAttack(); yield break; }
            if (t < lockAt) lungeDir = NexugoMotor.FlatDirection(transform.position, player.position, lungeDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lungeDir), Time.deltaTime * 14f);
            motor.Stop();

            WindupProgress = t / windupDuration;
            ShowTelegraph(lungeDir, lungeDistance, WindupProgress, t >= lockAt);
            t += Time.deltaTime;
            yield return null;
        }

        IsWindingUp = false;
        WindupProgress = 0f;
        HideTelegraph();
        transform.rotation = Quaternion.LookRotation(lungeDir);

        // 2) Bote curto e reto, 1 acerto no máximo
        IsLunging = true;
        PlayRandom(attackSounds);
        bool hasHit = false;
        t = 0f;
        while (t < lungeDuration)
        {
            if (!IsAlive) { CancelAttack(); yield break; }

            float speed = motor.HasWallAhead(lungeDir, 0.6f) ? 0f : lungeSpeed * Mathf.Lerp(1.1f, 0.6f, t / lungeDuration);
            rb.linearVelocity = new Vector3(lungeDir.x * speed, Mathf.Min(rb.linearVelocity.y, 0f), lungeDir.z * speed);

            if (!hasHit) hasHit = TryHitPlayer(lungeDir);

            t += Time.fixedDeltaTime;
            yield return new WaitForFixedUpdate();
        }

        IsLunging = false;
        motor.Stop();

        // 3) Recuperação (janela para punir)
        IsRecovering = true;
        t = 0f;
        while (t < recoveryDuration)
        {
            if (!IsAlive) { CancelAttack(); yield break; }
            motor.Stop();
            t += Time.deltaTime;
            yield return null;
        }
        IsRecovering = false;
        attackRoutine = null;
    }

    private bool TryHitPlayer(Vector3 dir)
    {
        // Hitbox justa: esfera pequena na frente da boca, na altura do corpo
        Vector3 center = transform.position + dir * (lungeHitRadius * 0.6f) + Vector3.up * 0.5f;
        Collider[] hits = Physics.OverlapSphere(center, lungeHitRadius, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hits.Length; i++)
        {
            if (!hits[i].CompareTag("Player")) continue;
            PlayerHealth ph = hits[i].GetComponent<PlayerHealth>() ?? hits[i].GetComponentInParent<PlayerHealth>();
            if (ph == null) continue;
            int dmg = health.isElite ? Mathf.RoundToInt(lungeDamage * 1.15f) : lungeDamage;
            ph.TakeMeleeDamage(dmg, gameObject);
            return true;
        }
        return false;
    }

    private void CancelAttack()
    {
        if (attackRoutine != null) { StopCoroutine(attackRoutine); attackRoutine = null; }
        IsWindingUp = IsLunging = IsRecovering = false;
        WindupProgress = 0f;
        HideTelegraph();
        if (rb != null && !rb.isKinematic) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
    }

    // ─────────────────────────── Telegrafia (marca no chão) ───────────────────────────

    private void CreateTelegraph()
    {
        var go = new GameObject("Nexugo_Telegraph");
        go.transform.SetParent(transform, false);
        telegraph = go.AddComponent<LineRenderer>();
        telegraph.useWorldSpace = true;
        telegraph.positionCount = 2;
        telegraph.numCapVertices = 4;
        telegraph.alignment = LineAlignment.TransformZ; // deitada no chão
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        telegraph.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        telegraph.receiveShadows = false;
        Shader s = Shader.Find("Sprites/Default");
        if (s != null) telegraph.material = new Material(s);
        telegraph.enabled = false;
    }

    private void ShowTelegraph(Vector3 dir, float length, float progress, bool locked)
    {
        if (telegraph == null) return;
        telegraph.enabled = true;
        telegraph.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        Vector3 start = transform.position + Vector3.up * 0.06f;
        telegraph.SetPosition(0, start);
        telegraph.SetPosition(1, start + dir * Mathf.Lerp(length * 0.4f, length + lungeHitRadius, progress));
        float width = lungeHitRadius * 2f * Mathf.Lerp(0.5f, 1f, progress);
        telegraph.startWidth = width;
        telegraph.endWidth = width * 0.7f;
        Color c = telegraphColor;
        c.a *= locked ? 1f : 0.55f; // fica mais forte quando a mira trava
        telegraph.startColor = c;
        telegraph.endColor = new Color(c.r, c.g, c.b, c.a * 0.35f);
    }

    private void HideTelegraph()
    {
        if (telegraph != null) telegraph.enabled = false;
    }

    // ─────────────────────────── Divisão ───────────────────────────

    private void Split()
    {
        if (hasSplit) return;
        hasSplit = true;
        CancelAttack();
        PlayRandom(splitSounds);

        RoomController room = health.owningRoom != null ? health.owningRoom : health.FindRoomController();

        // Drop e biomassa só na primeira divisão do Nexugo original (reconstruídos não dropam)
        if (!IsReconstructed)
        {
            EnemyDrops drops = GetComponent<EnemyDrops>();
            if (drops != null) drops.OnDeath();
            if (health.grantsBiomass && SuitHealingSystem.Instance != null)
                SuitHealingSystem.Instance.AddBiomass(health.isElite ? 40f : 8f);
        }

        // Fragmentos entram na sala ANTES do corpo sair (a sala nunca fica vazia no meio da troca)
        if (fragmentPrefab != null)
        {
            bool overCap = NexugoColony.AliveFragmentCount() + 4 > NexugoColony.MaxFragments;
            float angle0 = Random.Range(0f, 90f);
            for (int i = 0; i < 4; i++)
            {
                float a = (angle0 + i * 90f) * Mathf.Deg2Rad;
                Vector3 outDir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 pos = transform.position + outDir * 0.45f + Vector3.up * 0.15f;
                GameObject frag = Instantiate(fragmentPrefab, pos, Quaternion.LookRotation(outDir));
                frag.name = fragmentPrefab.name;
                NexugoColony.AddToRoom(frag, room);
                NexugoFragment_AI fai = frag.GetComponent<NexugoFragment_AI>();
                if (fai != null) fai.Launch(outDir * splitLaunchSpeed, room, overCap);
            }
        }
        else
        {
            Debug.LogWarning($"[NEXUGO] {name} sem fragmentPrefab: dividiu sem gerar fragmentos.");
        }

        NexugoColony.RemoveFromRoom(gameObject, room);
        NexugoColony.Unregister(this);

        // Esconde a barra de vida e deixa o animator fazer o "estouro" antes de destruir
        if (health.healthBarSlider != null) health.healthBarSlider.gameObject.SetActive(false);
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (rb != null) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }

        float delay = anim != null ? anim.PlaySplitBurst() : 0f;
        Destroy(gameObject, delay);
    }

    // ─────────────────────────── Util ───────────────────────────

    private void PlayRandom(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip == null) return;
        float vol = sfxVolume * GlobalAudioManager.SFXVolumeMultiplier;
        if (vol <= 0.001f) return;
        if (audioSource != null) audioSource.PlayOneShot(clip, vol);
        else AudioSource.PlayClipAtPoint(clip, transform.position, vol);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, activationDistance);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position + transform.forward * (lungeHitRadius * 0.6f) + Vector3.up * 0.5f, lungeHitRadius);
    }
}
