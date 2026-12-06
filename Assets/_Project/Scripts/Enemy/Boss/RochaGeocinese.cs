using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orbe de Geocinese (bola.prefab original) que orbita o Casulo na Fase 1.
/// Ciclo de Combate:
///  1. Gira suavemente ao redor do Casulo em formação coordenada.
///  2. Se o player encostar ou golpear o Orbe:
///     • Dispara uma onda de repulsão em área ampla com KNOCKBACK FORTE para trás (SEM DANO) + SFX,
///       jogando o player para longe do Casulo.
///     • Aguarda uma pausa curta (~0.70s) travando a mira no player com anel de perigo + linha + SFX de carga.
///     • Dispara em velocidade máxima direto para o ponto onde o player está -> PUM! Explosão AoE + SFX!
///       (Se o player ficar parado após o knockback, toma a explosão; se desviar/dar Dash, escapa limpo!)
///     • Regenera na órbita do Casulo após alguns segundos.
/// </summary>
public class RochaGeocinese : MonoBehaviour
{
    [Header("1. Repulsão Forte em Área (Sem Dano)")]
    [Tooltip("Velocidade horizontal instantânea do knockback que empurra o player bem para longe do Casulo.")]
    public float forcaDoKnockback = 40.5f;
    [Tooltip("Raio amplo da onda de repulsão ao acionar o orbe.")]
    public float raioRepulsaoArea = 6.0f;
    [Tooltip("Raio de proximidade física em que encostar no orbe já aciona o knockback + ataque.")]
    public float raioContatoPlayer = 2.15f;

    [Header("2. Telegrafia (Recuo) & Investida Precisa")]
    [Tooltip("Tempo de antecipação com recuo para trás antes do orbe se lançar.")]
    public float tempoDeEsperaAntesDoDisparo = 1.15f;
    [Tooltip("Velocidade do orbe ao disparar direto no ponto travado do player.")]
    public float velocidadeArremesso = 36.4f;
    public int danoExplosaoAoE = 22;
    public float raioExplosaoAoE = 3.6f;

    [Header("3. Áudio (SFX do Orbe)")]
    public AudioClip repulseSound;
    public AudioClip chargeSound;
    public AudioClip launchSound;
    public AudioClip explosionSound;
    [Range(0f, 1f)] public float sfxVolume = 0.85f;

    [Header("VFX")]
    public GameObject hitVFXPrefab;
    public GameObject vfxKnockbackPrefab;
    public GameObject destruicaoVFXPrefab;

    [Header("Configuração de Órbita")]
    public float alturaDoChao = 1.65f;
    public float raioOrbita = 3.65f;

    [Header("Rotação Coordenada Rítmica")]
    public bool usarRitmoCoordenado = true;
    public float velocidadeMin = 45f;
    public float velocidadeMax = 155f;
    public float frequenciaRitmo = 1.0f;

    private float offsetAngularSlot = 0f;
    private float anguloLocalFallback = 0f;
    private int slotIndex = 0;
    private float spawnAnimProgress = 0f;
    private float spawnGraceTimer = 0.85f;
    private Vector3 escalaOriginal = Vector3.one;

    private Transform centroCasulo;
    private CristalCasulo casuloPai;
    private Transform playerCached;
    private TrailRenderer orbTrail;

    private bool estaOrbitando = true;
    private bool jaFoiAcionado = false;
    private bool jaExplodiu = false;
    private GameObject dangerGroundRing;
    private LineRenderer aimGuideLine;

    private void Awake()
    {
        escalaOriginal = transform.localScale.sqrMagnitude > 0.001f ? transform.localScale : Vector3.one;
        GarantirComponentesDeColisao();
        SetupOrbTrail(isAttacking: false);
    }

    private void OnDestroy()
    {
        CleanupTelegraphs();
    }

    public void TakeDamage(int damage, bool isCritical = false) => AcionarOrbe();
    public void ReceberDano(int damage) => AcionarOrbe();

    private void GarantirComponentesDeColisao()
    {
        Collider col = GetComponent<Collider>();
        if (col == null) col = GetComponentInChildren<Collider>();
        if (col == null)
        {
            SphereCollider sc = gameObject.AddComponent<SphereCollider>();
            sc.radius = 0.90f;
            sc.isTrigger = true;
        }
        else
        {
            col.isTrigger = true;
        }

        // CRÍTICO: garante kinematic + sem gravidade e sem FreezeAll (para nunca travar a movimentação orbital!)
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = true;
        rb.constraints = RigidbodyConstraints.None;
    }

    private void SetupOrbTrail(bool isAttacking)
    {
        if (orbTrail == null) orbTrail = GetComponent<TrailRenderer>();
        if (orbTrail == null) orbTrail = gameObject.AddComponent<TrailRenderer>();
        if (orbTrail == null) return;

        orbTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        orbTrail.receiveShadows = false;
        if (orbTrail.sharedMaterial == null)
        {
            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh != null) orbTrail.material = new Material(sh);
        }
        orbTrail.numCornerVertices = 3;
        orbTrail.numCapVertices = 3;

        Gradient g = new Gradient();
        if (!isAttacking)
        {
            orbTrail.time = 0.28f;
            orbTrail.startWidth = 0.30f;
            orbTrail.endWidth = 0.0f;
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.55f, 0.25f, 0.95f), 0f), new GradientColorKey(new Color(0.25f, 0.85f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.42f, 0f), new GradientAlphaKey(0f, 1f) }
            );
        }
        else
        {
            orbTrail.time = 0.38f;
            orbTrail.startWidth = 0.85f;
            orbTrail.endWidth = 0.05f;
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.28f, 0.65f), 0f), new GradientColorKey(new Color(0.55f, 0.12f, 0.98f), 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) }
            );
        }
        orbTrail.colorGradient = g;
    }

    private void PlayOrbSfx(AudioClip clip, Vector3 pos, float volMult = 1f, float pitchMin = 0.92f, float pitchMax = 1.08f)
    {
        if (clip == null) return;
        GameObject audioObj = new GameObject("OrbSFX_OneShot");
        audioObj.transform.position = pos;
        AudioSource src = audioObj.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = Mathf.Clamp01(sfxVolume * volMult);
        src.pitch = Random.Range(pitchMin, pitchMax);
        src.spatialBlend = 0.7f;
        src.minDistance = 4f;
        src.maxDistance = 32f;
        if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null)
        {
            src.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
        }
        src.Play();
        Destroy(audioObj, (clip.length / Mathf.Max(0.25f, src.pitch)) + 0.15f);
    }

    public void ConfigurarOrbita(CristalCasulo casulo, float anguloInicial, float raio, float altura, float velMin = 45f, float velMax = 155f, int indiceSlot = 0)
    {
        casuloPai = casulo;
        centroCasulo = casulo != null ? casulo.transform : null;
        offsetAngularSlot = anguloInicial;
        anguloLocalFallback = anguloInicial;
        slotIndex = indiceSlot;
        raioOrbita = raio > 0f ? raio : 4.6f;
        alturaDoChao = altura > 0f ? Mathf.Clamp(altura, 1.40f, 2.25f) : 1.65f;
        velocidadeMin = velMin;
        velocidadeMax = velMax;
        estaOrbitando = true;
        jaFoiAcionado = false;
        jaExplodiu = false;
        if (escalaOriginal.sqrMagnitude < 0.001f) escalaOriginal = Vector3.one;
        spawnAnimProgress = 0f;
        spawnGraceTimer = 0.50f;
        transform.localScale = escalaOriginal * 0.65f;
        AtualizarPosicaoOrbita();
        if (orbTrail != null) orbTrail.Clear();
    }

    private Transform GetPlayer()
    {
        if (playerCached == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) playerCached = p.transform;
        }
        return playerCached;
    }

    private void Update()
    {
        if (!estaOrbitando || jaFoiAcionado) return;

        if (centroCasulo == null)
        {
            Destroy(gameObject);
            return;
        }

        if (spawnGraceTimer > 0f) spawnGraceTimer -= Time.deltaTime;

        if (spawnAnimProgress < 1f)
        {
            spawnAnimProgress = Mathf.Clamp01(spawnAnimProgress + Time.deltaTime * 2.8f);
            float ease = 1f - Mathf.Pow(1f - spawnAnimProgress, 3f);
            transform.localScale = escalaOriginal * Mathf.Lerp(0.65f, 1f, ease);
        }

        if (casuloPai == null)
        {
            float t = (Mathf.Sin(Time.time * frequenciaRitmo) + 1f) * 0.5f;
            float vel = usarRitmoCoordenado ? Mathf.Lerp(velocidadeMin, velocidadeMax, Mathf.SmoothStep(0f, 1f, t)) : velocidadeMin;
            anguloLocalFallback = (anguloLocalFallback + vel * Time.deltaTime) % 360f;
        }

        AtualizarPosicaoOrbita();

        // Detecta se o player encostou no orbe enquanto está batendo perto do Casulo
        if (spawnGraceTimer <= 0f)
        {
            Transform player = GetPlayer();
            if (player != null)
            {
                Vector3 flatOrb = new Vector3(transform.position.x, 0f, transform.position.z);
                Vector3 flatPlayer = new Vector3(player.position.x, 0f, player.position.z);
                if (Vector3.Distance(flatOrb, flatPlayer) <= raioContatoPlayer)
                {
                    AcionarOrbe();
                }
            }
        }
    }

    private void AtualizarPosicaoOrbita()
    {
        if (centroCasulo == null) return;
        float angDeg = casuloPai != null ? ((casuloPai.AnguloOrbitaGlobal + offsetAngularSlot) % 360f) : anguloLocalFallback;
        float rad = angDeg * Mathf.Deg2Rad;
        float bobbing = Mathf.Sin(Time.time * 2.5f + slotIndex * 2.1f) * 0.22f;
        float spawnYOffset = Mathf.Lerp(-1.2f, 0f, 1f - Mathf.Pow(1f - spawnAnimProgress, 2f));

        Vector3 novaPos = centroCasulo.position + new Vector3(
            Mathf.Cos(rad) * raioOrbita,
            alturaDoChao + bobbing + spawnYOffset,
            Mathf.Sin(rad) * raioOrbita
        );
        transform.position = novaPos;
        transform.Rotate(new Vector3(36f, 130f, 20f) * Time.deltaTime, Space.Self);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other == null || jaFoiAcionado || spawnGraceTimer > 0f) return;

        bool acionou = other.GetComponent<WeaponHitbox>() != null
                    || other.GetComponentInParent<WeaponHitbox>() != null
                    || other.CompareTag("Player")
                    || other.GetComponentInParent<PlayerHealth>() != null
                    || (other.transform.root != null && other.transform.root.CompareTag("Player"));

        if (acionou)
        {
            AcionarOrbe();
        }
    }

    public void AcionarOrbe()
    {
        if (jaFoiAcionado || spawnGraceTimer > 0f) return;
        jaFoiAcionado = true;
        estaOrbitando = false;
        transform.localScale = escalaOriginal;

        Transform player = GetPlayer();

        // PASSO 1: Onda de Knockback FORTE em área ampla (SEM DANO) + SFX!
        AplicarOndaDeKnockbackEmArea(player != null ? player.gameObject : null);

        // PASSO 2 & 3: Mira rápida enquanto o player vai pra trás -> investida em velocidade máxima -> PUM!
        StartCoroutine(RotinaCargaEInvestida(player != null ? player.gameObject : null));
    }

    private void AplicarOndaDeKnockbackEmArea(GameObject playerFallback)
    {
        Vector3 origem = transform.position;
        Vector3 centroRef = centroCasulo != null ? centroCasulo.position : origem;

        // Onda visual grande e clara indicando repulsão (Ciano/Violeta, sem dano)
        VFX_BossShockwave.CriarEfeitoOndaDeChoque(origem, raioRepulsaoArea, new Color(0.20f, 0.92f, 1f, 0.95f), new Color(0.55f, 0.20f, 1f, 0f), 0.35f, 1.35f);
        PlayOrbSfx(repulseSound, origem, 1.0f, 0.95f, 1.08f);
        BossController.TriggerCameraShake(0.20f, 0.14f);

        // Empurra o player bem para longe do Casulo em toda a área ampla (ZERO dano!)
        Collider[] hits = Physics.OverlapSphere(origem, raioRepulsaoArea, ~0, QueryTriggerInteraction.Collide);
        HashSet<Rigidbody> empurrados = new HashSet<Rigidbody>();
        foreach (Collider c in hits)
        {
            if (c == null) continue;
            if (!c.CompareTag("Player") && (c.transform.root == null || !c.transform.root.CompareTag("Player"))) continue;
            Rigidbody rbPlayer = c.GetComponent<Rigidbody>();
            if (rbPlayer == null) rbPlayer = c.GetComponentInParent<Rigidbody>();
            if (rbPlayer != null && !rbPlayer.isKinematic && empurrados.Add(rbPlayer))
            {
                EmpurrarParaLonge(rbPlayer, centroRef);
            }
        }

        // Garante o empurrão se acionado no limite por arma longa
        if (empurrados.Count == 0 && playerFallback != null)
        {
            Rigidbody rbPlayer = playerFallback.GetComponent<Rigidbody>();
            if (rbPlayer == null) rbPlayer = playerFallback.GetComponentInParent<Rigidbody>();
            if (rbPlayer != null && !rbPlayer.isKinematic)
            {
                EmpurrarParaLonge(rbPlayer, centroRef);
            }
        }
    }

    private void EmpurrarParaLonge(Rigidbody rbPlayer, Vector3 centroRef)
    {
        Vector3 dir = rbPlayer.transform.position - centroRef;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = rbPlayer.transform.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        dir.Normalize();

        float knockSpeed = Mathf.Max(22f, forcaDoKnockback);
        PlayerM playerMove = rbPlayer.GetComponent<PlayerM>();
        if (playerMove == null) playerMove = rbPlayer.GetComponentInParent<PlayerM>();

        if (playerMove != null)
        {
            // Usa o canal oficial de knockback do PlayerM para NÃO ser cancelado pelo MovePlayer no FixedUpdate seguinte!
            playerMove.ApplyExternalKnockback(dir * knockSpeed, 0.42f);
        }
        else
        {
            rbPlayer.linearVelocity = new Vector3(dir.x * knockSpeed, Mathf.Min(rbPlayer.linearVelocity.y, 0f), dir.z * knockSpeed);
        }
    }

    private GameObject CriarAnelPerigoChao(Vector3 pos, float radius, Color cor)
    {
        GameObject ring = new GameObject("Orb_DangerGroundRing");
        ring.transform.position = pos;

        LineRenderer lr = ring.AddComponent<LineRenderer>();
        lr.positionCount = 28;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.startWidth = 0.17f;
        lr.endWidth = 0.17f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = cor;
        lr.endColor = cor;

        for (int i = 0; i < 28; i++)
        {
            float a = (i / 28f) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
        return ring;
    }

    private LineRenderer CriarLinhaMira()
    {
        GameObject lineObj = new GameObject("Orb_AimGuideLine");
        LineRenderer lr = lineObj.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.startWidth = 0.14f;
        lr.endWidth = 0.05f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = new Color(1f, 0.25f, 0.65f, 0.90f);
        lr.endColor = new Color(0.55f, 0.15f, 1f, 0.35f);
        return lr;
    }

    private void CleanupTelegraphs()
    {
        if (dangerGroundRing != null) { Destroy(dangerGroundRing); dangerGroundRing = null; }
        if (aimGuideLine != null) { Destroy(aimGuideLine.gameObject); aimGuideLine = null; }
    }

    private IEnumerator RotinaCargaEInvestida(GameObject player)
    {
        Vector3 posCarga = transform.position;
        float tempoCarga = Mathf.Clamp(tempoDeEsperaAntesDoDisparo, 0.85f, 1.80f);

        SetupOrbTrail(isAttacking: true);
        PlayOrbSfx(chargeSound, posCarga, 0.85f, 0.96f, 1.08f);

        aimGuideLine = CriarLinhaMira();
        float groundY = player != null ? player.transform.position.y : (centroCasulo != null ? centroCasulo.position.y : 0f);
        Vector3 pontoAlvoTravado = player != null ? player.transform.position : transform.position + transform.forward * 8f;
        dangerGroundRing = CriarAnelPerigoChao(new Vector3(pontoAlvoTravado.x, groundY + 0.07f, pontoAlvoTravado.z), raioExplosaoAoE, new Color(1f, 0.20f, 0.48f, 0.88f));
        LineRenderer ringLr = dangerGroundRing != null ? dangerGroundRing.GetComponent<LineRenderer>() : null;

        // 1. Antecipação longa com RECUO PARA TRÁS (efeito estilingue):
        //    • Primeiros 68%: recua suavemente na direção oposta ao player enquanto acompanha a posição dele.
        //    • Últimos 32%: TRAVA o alvo (anel pisca em alerta branco/vermelho) e vibra tenso pronto para disparar!
        float elapsed = 0f;
        float lockMoment = tempoCarga * 0.68f;
        Vector3 dirParaPlayer = Vector3.ProjectOnPlane(pontoAlvoTravado - posCarga, Vector3.up);
        if (dirParaPlayer.sqrMagnitude < 0.01f) dirParaPlayer = transform.forward;
        dirParaPlayer.Normalize();

        while (elapsed < tempoCarga)
        {
            elapsed += Time.deltaTime;
            float p = Mathf.Clamp01(elapsed / tempoCarga);
            bool travado = elapsed > lockMoment;

            if (player != null && !travado)
            {
                pontoAlvoTravado = player.transform.position;
                groundY = pontoAlvoTravado.y;
                Vector3 liveDir = Vector3.ProjectOnPlane(pontoAlvoTravado - posCarga, Vector3.up);
                if (liveDir.sqrMagnitude > 0.01f) dirParaPlayer = liveDir.normalized;
            }

            // Recuo expressivo para trás (até 1.85m na direção oposta ao alvo + leve subida)
            float pullbackT = Mathf.Clamp01(p / 0.72f);
            float pullbackEase = 1f - Mathf.Pow(1f - pullbackT, 3f);
            Vector3 recuoOffset = -dirParaPlayer * (1.85f * pullbackEase) + Vector3.up * (0.55f * pullbackEase);

            float shakeAmp = travado ? 0.16f : Mathf.Lerp(0.03f, 0.09f, p);
            float pulse = (Mathf.Sin(elapsed * (travado ? 38f : 22f)) + 1f) * 0.5f;

            transform.position = posCarga + recuoOffset + Random.insideUnitSphere * shakeAmp;
            transform.localScale = escalaOriginal * Mathf.Lerp(1.0f, 1.28f, pullbackEase) * (1f + pulse * (travado ? 0.09f : 0.04f));
            transform.Rotate(Vector3.up * (360f + p * 640f) * Time.deltaTime, Space.Self);

            if (aimGuideLine != null)
            {
                aimGuideLine.SetPosition(0, transform.position);
                aimGuideLine.SetPosition(1, new Vector3(pontoAlvoTravado.x, groundY + 1.0f, pontoAlvoTravado.z));
                if (travado)
                {
                    Color lockCol = Color.Lerp(new Color(1f, 0.15f, 0.25f, 0.95f), Color.white, pulse * 0.65f);
                    aimGuideLine.startColor = lockCol;
                    aimGuideLine.endColor = lockCol;
                }
            }
            if (dangerGroundRing != null)
            {
                dangerGroundRing.transform.position = new Vector3(pontoAlvoTravado.x, groundY + 0.07f, pontoAlvoTravado.z);
                if (ringLr != null && travado)
                {
                    Color ringCol = Color.Lerp(new Color(1f, 0.18f, 0.25f, 0.95f), Color.white, pulse * 0.55f);
                    ringLr.startColor = ringCol;
                    ringLr.endColor = ringCol;
                }
            }

            yield return null;
        }

        if (aimGuideLine != null) { Destroy(aimGuideLine.gameObject); aimGuideLine = null; }

        // 2. INVESTIDA PRECISA direto no ponto travado (altura do peito, NUNCA raspando no chão antes do destino!)
        Vector3 destino = new Vector3(pontoAlvoTravado.x, groundY + 1.05f, pontoAlvoTravado.z);
        Vector3 vetorVoo = destino - transform.position;
        float distTotal = vetorVoo.magnitude;
        Vector3 direcaoDisparo = distTotal > 0.01f ? (vetorVoo / distTotal) : dirParaPlayer;
        Vector3 flatDirDisparo = Vector3.ProjectOnPlane(direcaoDisparo, Vector3.up).normalized;

        float vel = Mathf.Clamp(velocidadeArremesso, 24f, 52f);
        PlayOrbSfx(launchSound, transform.position, 0.95f, 0.96f, 1.08f);

        float tempoVoo = 0f;
        float maxTempoVoo = Mathf.Clamp((distTotal / Mathf.Max(1f, vel)) + 0.35f, 0.45f, 1.6f);
        while (tempoVoo < maxTempoVoo)
        {
            float dt = Time.deltaTime;
            tempoVoo += dt;

            Vector3 prevPos = transform.position;
            Vector3 step = direcaoDisparo * (vel * dt);
            float stepDist = step.magnitude;

            bool bateu = false;
            if (stepDist > 0.001f)
            {
                RaycastHit[] hits = Physics.SphereCastAll(prevPos, 0.52f, direcaoDisparo, stepDist, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider c = hits[i].collider;
                    if (c == null || c.transform.IsChildOf(transform)) continue;
                    if (centroCasulo != null && c.transform.IsChildOf(centroCasulo)) continue;
                    if (c.GetComponent<RochaGeocinese>() != null || c.GetComponentInParent<RochaGeocinese>() != null) continue;

                    // Impacto direto no Player sempre detona na hora!
                    bool isPlayer = c.CompareTag("Player")
                                 || c.GetComponentInParent<PlayerHealth>() != null
                                 || (c.transform.root != null && c.transform.root.CompareTag("Player"));
                    if (isPlayer)
                    {
                        transform.position = hits[i].point;
                        bateu = true;
                        break;
                    }

                    // IGNORA o chão (normal apontando para cima >= 0.55) para NUNCA explodir antes do alvo!
                    // Só detona em paredes verticais sólidas fora de inimigos.
                    bool isVerticalWall = Mathf.Abs(hits[i].normal.y) < 0.55f && !c.CompareTag("Enemy");
                    if (isVerticalWall)
                    {
                        transform.position = hits[i].point;
                        bateu = true;
                        break;
                    }
                }
            }

            if (bateu) break;

            Vector3 nextPos = prevPos + step;
            Vector3 remainingFlat = Vector3.ProjectOnPlane(destino - nextPos, Vector3.up);
            bool chegouOuPassou = remainingFlat.magnitude <= 0.55f
                               || Vector3.Dot(remainingFlat, flatDirDisparo) <= 0f;

            if (chegouOuPassou)
            {
                transform.position = destino;
                break;
            }

            transform.position = nextPos;
            transform.Rotate(Vector3.forward * 760f * dt, Space.Self);

            yield return null;
        }

        ExplodirAoE();
    }

    private void ExplodirAoE()
    {
        if (jaExplodiu) return;
        jaExplodiu = true;

        CleanupTelegraphs();

        Vector3 posExplosao = transform.position;

        PlayOrbSfx(explosionSound, posExplosao, 1.0f, 0.92f, 1.06f);
        VFX_BossShockwave.CriarEfeitoOndaDeChoque(posExplosao, raioExplosaoAoE, new Color(0.95f, 0.22f, 0.72f, 1f), new Color(0.45f, 0.10f, 0.95f, 0f), 0.38f, 1.35f);
        SpawnOrbExplosionParticles(posExplosao);
        BossController.TriggerCameraShake(0.28f, 0.20f);

        if (destruicaoVFXPrefab != null)
        {
            Instantiate(destruicaoVFXPrefab, posExplosao, Quaternion.identity);
        }

        Collider[] hits = Physics.OverlapSphere(posExplosao, raioExplosaoAoE, ~0, QueryTriggerInteraction.Collide);
        HashSet<PlayerHealth> atingidos = new HashSet<PlayerHealth>();
        foreach (Collider hit in hits)
        {
            if (hit == null) continue;
            if (hit.CompareTag("Player") || (hit.transform.root != null && hit.transform.root.CompareTag("Player")))
            {
                PlayerHealth ph = hit.GetComponent<PlayerHealth>();
                if (ph == null) ph = hit.GetComponentInParent<PlayerHealth>();
                if (ph != null && atingidos.Add(ph))
                {
                    ph.TakeDamage(danoExplosaoAoE, gameObject);
                }
            }
        }

        if (casuloPai != null)
        {
            casuloPai.AgendarRegeneracaoDeOrbe(casuloPai.delayRegeneracaoOrbe, slotIndex);
        }

        Destroy(gameObject);
    }

    private void SpawnOrbExplosionParticles(Vector3 pos)
    {
        GameObject fx = new GameObject("VFX_OrbExplosionBurst");
        fx.transform.position = pos;
        ParticleSystem ps = fx.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 0.4f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 10.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.11f, 0.25f);
        main.gravityModifier = 1.3f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.16f, 0.04f, 0.32f, 0.95f), new Color(0.88f, 0.22f, 0.72f, 0.95f));

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 22, 32) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.45f;

        var sizeOver = ps.sizeOverLifetime;
        sizeOver.enabled = true;
        sizeOver.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));

        var rend = fx.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.material = new Material(Shader.Find("Sprites/Default"));
        }

        ps.Play();
        Destroy(fx, 1.0f);
    }
}
