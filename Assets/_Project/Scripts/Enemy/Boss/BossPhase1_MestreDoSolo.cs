using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Controlador da Fase 1 - Mestre do Solo
/// O Boss fica escondido em um Casulo.
/// Ele prende o jogador em Círculos (Pilares) ou Quadrados (Espinhos) e invoca mobs.
/// </summary>
[RequireComponent(typeof(BossController))]
public class BossPhase1_MestreDoSolo : MonoBehaviour
{
    [Header("Referências")]
    private BossController bossController;
    private BossPhase1_MobSpawner mobSpawner;
    private NavMeshAgent agent;
    private Animator animator;
    private Transform playerTransform;
    private Rigidbody rb;
    private Collider bossCollider; 
    private List<Renderer> renderersDoBoss = new List<Renderer>();

    [Header("Prefabs dos Ataques")]
    public GameObject pilarPrefab;
    public GameObject espinhoPrefab;

    [Header("Visuais do Cristal (Fase 1)")]
    [Tooltip("Arraste o prefab do cristal")]
    public GameObject cristalPrefab;
    private GameObject cristalInstanciado;

    [Header("Configurações de Combate")]
    public float offsetAlturaFinal = -1.5f;
    public float tempoEntreAtaques = 3.4f;
    public float raioDaPrisao = 10f;
    public float profundidadeSpawn = 4f;
    public float tempoEmergindo = 0.5f;
    public float tempoVidaPrisao = 6f;
    public float distanciaRecuo = 5f;

    private bool phase1Ativa = false;
    private bool atacando = false;
    public bool Atacando => atacando;
    private List<GameObject> activePrisonObjects = new List<GameObject>();

    /// <summary>
    /// Verifica se já existem pilares de cristal ou espinhos ativos na cena.
    /// Se houver pelo menos um pilar/espinho, impede novas invocações sobrepostas.
    /// </summary>
    public bool ExistemPilaresNaCena()
    {
        // 1. Limpa e verifica a lista interna de instâncias criadas
        activePrisonObjects.RemoveAll(item => item == null);
        if (activePrisonObjects.Count > 0) return true;

        // 2. Busca componentes CrystalPillar ativos na cena
        CrystalPillar[] pilares = Object.FindObjectsByType<CrystalPillar>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        if (pilares != null && pilares.Length > 0)
        {
            for (int i = 0; i < pilares.Length; i++)
            {
                if (pilares[i] != null && pilares[i].gameObject.activeInHierarchy)
                    return true;
            }
        }

        // 3. Busca componentes SpikeDamageDealer ativos na cena
        SpikeDamageDealer[] espinhos = Object.FindObjectsByType<SpikeDamageDealer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        if (espinhos != null && espinhos.Length > 0)
        {
            for (int i = 0; i < espinhos.Length; i++)
            {
                if (espinhos[i] != null && espinhos[i].gameObject.activeInHierarchy)
                    return true;
            }
        }

        return false;
    }

    private void Awake()
    {
        bossController = GetComponent<BossController>();
        mobSpawner = GetComponent<BossPhase1_MobSpawner>();
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
        rb = GetComponent<Rigidbody>();
        bossCollider = GetComponent<Collider>();

#if UNITY_EDITOR
        if (cristalPrefab == null)
        {
            cristalPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/Teste_casulo.prefab");
        }
        if (pilarPrefab == null)
        {
            pilarPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/Pilar_Cristal_Base.prefab");
        }
        if (espinhoPrefab == null)
        {
            espinhoPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/Espinhos_Cristal.prefab");
        }
#endif
        if (cristalPrefab == null)
        {
            cristalPrefab = Resources.Load<GameObject>("Teste_casulo") 
                         ?? Resources.Load<GameObject>("Enemies/Boss/Teste_casulo");
        }
        if (pilarPrefab == null)
        {
            pilarPrefab = Resources.Load<GameObject>("Pilar_Cristal_Base") 
                       ?? Resources.Load<GameObject>("Enemies/Boss/Pilar_Cristal_Base");
        }
        if (espinhoPrefab == null)
        {
            espinhoPrefab = Resources.Load<GameObject>("Espinhos_Cristal") 
                         ?? Resources.Load<GameObject>("Enemies/Boss/Espinhos_Cristal");
        }
        
        // Coleta apenas os renderers do modelo da Fase 2 (nunca os da Fase 3 desativada!)
        Transform visualRoot = (bossController != null && bossController.visualPhase2 != null)
            ? bossController.visualPhase2.transform
            : transform;
        Renderer[] todosRenderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in todosRenderers)
        {
            if (r != null && r.gameObject != gameObject && !(r is ParticleSystemRenderer))
            {
                if (bossController != null && bossController.visualPhase3 != null && r.transform.IsChildOf(bossController.visualPhase3.transform))
                    continue;
                renderersDoBoss.Add(r);
            }
        }
    }

    private void OnEnable()
    {
        BossEvents.OnPhaseChanged += ControlarFase;
        BossEvents.OnBossFightStarted += BuscarPlayer;
    }

    private void OnDisable()
    {
        BossEvents.OnPhaseChanged -= ControlarFase;
        BossEvents.OnBossFightStarted -= BuscarPlayer;
    }

    private void BuscarPlayer()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) playerTransform = p.transform;
    }

    public void ControlarFase(int novaFase)
    {
        if (novaFase == 1)
        {
            phase1Ativa = true;
            
            // 1. TÉCNICA DO FANTASMA: Esconde o modelo do Boss para que apenas o Casulo fique visível
            if (agent != null) agent.enabled = false; 
            if (rb != null) rb.isKinematic = true;
            if (bossCollider != null) bossCollider.enabled = false;
            foreach (Renderer r in renderersDoBoss) { if (r != null) r.enabled = false; }

            // Destroi casulo anterior se existir
            if (cristalInstanciado != null)
            {
                Destroy(cristalInstanciado);
                cristalInstanciado = null;
            }

            // Garante auto-carregamento do prefab do casulo
#if UNITY_EDITOR
            if (cristalPrefab == null)
            {
                cristalPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/Teste_casulo.prefab");
            }
#endif
            if (cristalPrefab == null)
            {
                cristalPrefab = Resources.Load<GameObject>("Teste_casulo") ?? Resources.Load<GameObject>("Enemies/Boss/Teste_casulo");
            }

            // 2. Instancia o Casulo (com tag Enemy e colisor sólido medido pelos Bounds REAIS da malha do cristal!)
            if (cristalPrefab != null)
            {
                cristalInstanciado = Instantiate(cristalPrefab, transform.position, transform.rotation);
                cristalInstanciado.name = "Casulo_Boss_Fase1";
                cristalInstanciado.tag = "Enemy";

                // Mede os bounds reais da malha do Casulo (incluindo MeshRenderer e SkinnedMeshRenderer)
                float worldRadius = 2.85f;
                float worldHeight = 4.8f;
                Vector3 localBoundsCenter = new Vector3(0f, 2.4f, 0f);
                Renderer[] casuloRenderers = cristalInstanciado.GetComponentsInChildren<Renderer>(true);
                bool foundCrystalBounds = false;
                Bounds combined = new Bounds(cristalInstanciado.transform.position + Vector3.up * 2.0f, Vector3.one);
                for (int i = 0; i < casuloRenderers.Length; i++)
                {
                    Renderer r = casuloRenderers[i];
                    if (r == null || !r.enabled || r is ParticleSystemRenderer || r is TrailRenderer) continue;
                    if (!foundCrystalBounds)
                    {
                        combined = r.bounds;
                        foundCrystalBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(r.bounds);
                    }
                }
                if (foundCrystalBounds)
                {
                    worldRadius = Mathf.Clamp(Mathf.Max(combined.extents.x, combined.extents.z) * 0.98f, 2.55f, 3.80f);
                    worldHeight = Mathf.Clamp(combined.size.y, 4.0f, 7.2f);
                    localBoundsCenter = cristalInstanciado.transform.InverseTransformPoint(combined.center);
                }

                float scaleComp = Mathf.Max(0.1f, Mathf.Abs(cristalInstanciado.transform.lossyScale.x));

                CapsuleCollider casuloCol = cristalInstanciado.GetComponent<CapsuleCollider>();
                if (casuloCol == null) casuloCol = cristalInstanciado.AddComponent<CapsuleCollider>();
                casuloCol.radius = worldRadius / scaleComp;
                casuloCol.height = worldHeight / scaleComp;
                casuloCol.center = foundCrystalBounds ? localBoundsCenter : new Vector3(0f, (worldHeight * 0.5f) / scaleComp, 0f);
                casuloCol.isTrigger = false; // SÓLIDO exatamente centrado na malha do cristal — impede entrar dentro do Casulo!

                Collider[] allCasuloCols = cristalInstanciado.GetComponentsInChildren<Collider>(true);
                foreach (Collider c in allCasuloCols)
                {
                    if (c == casuloCol) continue;
                    // BoxCollider na raiz vira hurtbox trigger +0.60m fora da parede sólida para toda arma acertar fácil!
                    if (c is BoxCollider bc && c.gameObject == cristalInstanciado)
                    {
                        float hurtDiameter = (worldRadius + 0.60f) * 2f;
                        bc.isTrigger = true;
                        bc.size = new Vector3(hurtDiameter / scaleComp, worldHeight / scaleComp, hurtDiameter / scaleComp);
                        bc.center = casuloCol.center;
                    }
                    else
                    {
                        c.isTrigger = true;
                    }
                }

                // 3. PREPARA O CASULO E O GATILHO DE MORTE
                DummyHealth casuloHealth = cristalInstanciado.GetComponent<DummyHealth>();
                if (casuloHealth != null)
                {
                    if (bossController == null) bossController = GetComponent<BossController>() ?? GetComponentInParent<BossController>();
                    DummyHealth vidaDoBoss = (bossController != null) ? bossController.GetComponent<DummyHealth>() : GetComponent<DummyHealth>();
                    float limiteFase2 = (bossController != null && bossController.phaseConfig != null) ? bossController.phaseConfig.phase2Threshold : 0.7f;
                    
                    int maxHpBoss = (vidaDoBoss != null) ? vidaDoBoss.maxHealth : 5600;
                    int danoNecessario = Mathf.RoundToInt(maxHpBoss * (1f - limiteFase2));
                    casuloHealth.maxHealth = Mathf.Max(100, danoNecessario);
                    // Carapaça de cristal do Casulo reduz dano de projéteis/arremesso em 30%
                    casuloHealth.projectileResistance = Mathf.Max(casuloHealth.projectileResistance, 0.30f);
                    // Altura do peito/olhos (2.5m) + deslocamento à frente pela câmera em DummyHealth — sempre dentro da tela!
                    casuloHealth.textOffset = new Vector3(0f, 2.5f, 0f);
                    if (casuloHealth.floatingDamageTextPrefab == null && vidaDoBoss != null && vidaDoBoss.floatingDamageTextPrefab != null)
                    {
                        casuloHealth.floatingDamageTextPrefab = vidaDoBoss.floatingDamageTextPrefab;
                    }
                    casuloHealth.ResetHealth();

                    // Conecta com o script CristalCasulo se houver
                    CristalCasulo casuloScript = cristalInstanciado.GetComponent<CristalCasulo>();
                    if (casuloScript != null)
                    {
                        casuloScript.Setup(vidaDoBoss);
                    }
                }
            }
            else
            {
                Debug.LogWarning("[BossPhase1_MestreDoSolo] ⚠️ cristalPrefab (Teste_casulo) não encontrado para instanciar!");
            }

            // Inicia rotina de ataques se a IA estiver ativa
            StopAllCoroutines();
            if (bossController == null || !bossController.OverrideMovement)
            {
                StartCoroutine(RotinaDeAtaquesFase1());
            }
            Debug.Log("[Fase 1] Mestre do Solo: Casulo Ativado!");
        }
        else
        {
            // FIM DA FASE 1
            phase1Ativa = false; 
            StopAllCoroutines();
            atacando = false;

            // Retrai suavemente quaisquer pilares/espinhos vivos de volta pro chão ao encerrar a Fase 1
            activePrisonObjects.RemoveAll(item => item == null);
            foreach (GameObject obj in activePrisonObjects)
            {
                if (obj == null) continue;
                PillarRetractBehaviour retract = obj.GetComponent<PillarRetractBehaviour>() ?? obj.AddComponent<PillarRetractBehaviour>();
                retract.TriggerImmediateRetract(0.38f);
            }
            activePrisonObjects.Clear();

            // DESTROI O CASULO CASO AINDA EXISTA NA CENA
            if (cristalInstanciado != null)
            {
                Destroy(cristalInstanciado);
                cristalInstanciado = null;
            }

            // Devolve o visual sólido para o Boss (somente na Fase 2; na Fase 3 quem assume é visualPhase3)
            if (novaFase == 2)
            {
                foreach (Renderer r in renderersDoBoss) { if (r != null) r.enabled = true; }
            }
            if (bossCollider != null) bossCollider.enabled = true;
            if (rb != null) 
            {
                rb.isKinematic = true;
                rb.constraints = RigidbodyConstraints.FreezeAll;
                rb.linearVelocity = Vector3.zero;
            }
            if (agent != null) 
            {
                agent.enabled = true;
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }
                // Respeita PowerUP/transição em andamento para não destravar o agente durante a cutscene de Fase 2
                if (agent.isOnNavMesh && (bossController == null || (bossController.CanInitiateAction && !bossController.OverrideMovement)))
                {
                    agent.isStopped = false;
                }
            }
            
            Debug.Log($"[Fase 1] Fim da Fase 1! Boss revelado para a Fase {novaFase}.");
        }
    }

    // =====================================================
    // MÁQUINA DE ATAQUES
    // =====================================================
    private IEnumerator RotinaDeAtaquesFase1()
    {
        bool preferPrison = true;
        yield return new WaitForSeconds(tempoEntreAtaques);

        while (phase1Ativa && bossController != null)
        {
            if (!bossController.CanInitiateAction || bossController.OverrideMovement || atacando)
            {
                yield return null;
                continue;
            }

            // A janela entre a prisão e o raio permite procurar uma rota de fuga.
            if (preferPrison && (pilarPrefab || espinhoPrefab) && !ExistemPilaresNaCena())
            {
                bool spikes = !pilarPrefab || (espinhoPrefab && Random.value < 0.5f);
                yield return StartCoroutine(Ataque_Prisao(spikes ? espinhoPrefab : pilarPrefab, spikes));
                if (!phase1Ativa) yield break;
                if (mobSpawner != null)
                    mobSpawner.SpawnWave(spikes ? BossPhase1_MobSpawner.WaveType.PostPrison_Spike
                                                : BossPhase1_MobSpawner.WaveType.PostPrison_Pillar);
                preferPrison = false;
                yield return new WaitForSeconds(tempoEntreAtaques * 0.65f);
            }
            else
            {
                bossController.PerformGolemStunCast(stunRadius: 4.5f, stunDuration: 2f, telegraphTime: 0.95f);
                while (phase1Ativa && bossController != null && !bossController.CanInitiateAction)
                    yield return null;

                preferPrison = true;
                yield return new WaitForSeconds(tempoEntreAtaques);
            }
        }
    }

    private enum FormacaoPrisao
    {
        CirculoOrganico,
        MeiaLuaFrontal,
        CorredorDuplo,
        TrianguloFechado,
        EstrelaAlternada,
        ClusterDisperso
    }

    private int ultimaFormacaoUsada = -1;

    // =====================================================
    // LÓGICA DE GERAR AS PRISÕES (FORMAÇÕES VARIADAS + TELEGRAPH + RETORNO AO CHÃO)
    // =====================================================
    private IEnumerator Ataque_Prisao(GameObject prefabObstaculo, bool formatoQuadrado, bool bypassPillarsCheck = false)
    {
        // Se o prefab for nulo ou se já houver pilares/espinhos ativos na arena (sem bypass), cancela
        if (prefabObstaculo == null || (!bypassPillarsCheck && ExistemPilaresNaCena()))
        {
            yield break;
        }

        if (bypassPillarsCheck)
        {
            activePrisonObjects.RemoveAll(item => item == null);
            foreach (var old in activePrisonObjects)
            {
                if (old != null)
                {
                    PillarRetractBehaviour r = old.GetComponent<PillarRetractBehaviour>() ?? old.AddComponent<PillarRetractBehaviour>();
                    r.TriggerImmediateRetract(0.30f);
                }
            }
            activePrisonObjects.Clear();
        }

        atacando = true;
        List<GameObject> marcasTelegraph = new List<GameObject>();

        try
        {
            // Congela 100% a movimentação do Boss durante a conjuração
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }

            if (animator != null && bossController != null && bossController.CurrentPhase >= 2)
            {
                animator.ResetTrigger("Spell");
                animator.SetTrigger("Spell");
                animator.Play("SpellGround", 0, 0f);
            }

            if (bossController != null)
            {
                bossController.PlayPillarSummonSound();
            }

            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            if (playerTransform != null && bossController != null && bossController.CurrentPhase >= 2)
            {
                Vector3 direcaoOlhar = (playerTransform.position - transform.position).normalized;
                direcaoOlhar.y = 0;
                if (direcaoOlhar.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.LookRotation(direcaoOlhar);
            }

            Vector3 centro = playerTransform != null ? playerTransform.position : (transform.position + transform.forward * 4f);
            float baseRadius = Mathf.Max(3.4f, raioDaPrisao + 1.2f);

            // Sorteia uma entre 6 formações variadas sem repetir a anterior
            int totalFormacoes = System.Enum.GetValues(typeof(FormacaoPrisao)).Length;
            int escolha = Random.Range(0, totalFormacoes);
            if (escolha == ultimaFormacaoUsada) escolha = (escolha + Random.Range(1, totalFormacoes)) % totalFormacoes;
            ultimaFormacaoUsada = escolha;
            FormacaoPrisao formacao = (FormacaoPrisao)escolha;

            List<Vector3> posicoesFinais = GerarPosicoesFormacao(formacao, centro, baseRadius, formatoQuadrado);

            // 1. Marcação no chão (0.50s de telegrafia antes dos pilares emergirem!)
            Color corMarca = formatoQuadrado ? new Color(0.95f, 0.25f, 0.55f, 0.85f) : new Color(0.45f, 0.85f, 1.0f, 0.85f);
            for (int i = 0; i < posicoesFinais.Count; i++)
            {
                Vector3 groundMarkPos = posicoesFinais[i];
                groundMarkPos.y = ResolveGroundY(groundMarkPos, transform.position.y) + 0.05f;
                marcasTelegraph.Add(CriarMarcaErupcaoChao(groundMarkPos, corMarca));
            }

            BossController.TriggerCameraShake(0.18f, 0.07f);
            yield return new WaitForSeconds(0.50f);

            // Remove as marcas de aviso no momento em que os pilares rompem o solo
            for (int i = 0; i < marcasTelegraph.Count; i++)
            {
                if (marcasTelegraph[i] != null) Destroy(marcasTelegraph[i]);
            }
            marcasTelegraph.Clear();

            // 2. Instancia pilares/espinhos no subsolo com inclinação orgânica leve + partículas de erupção
            List<Transform> objetosCriados = new List<Transform>();
            for (int i = 0; i < posicoesFinais.Count; i++)
            {
                Vector3 posFinal = posicoesFinais[i];
                float groundY = ResolveGroundY(posFinal, transform.position.y);
                posFinal.y = groundY + offsetAlturaFinal;
                posicoesFinais[i] = posFinal;

                Vector3 posSubsolo = posFinal + (Vector3.down * profundidadeSpawn);

                if (prefabObstaculo != null)
                {
                    Vector3 toCenter = centro - posFinal;
                    toCenter.y = 0f;
                    Quaternion baseRot = toCenter.sqrMagnitude > 0.01f
                        ? Quaternion.LookRotation(toCenter.normalized)
                        : Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                    // Inclinação orgânica leve (±14°), giro Y variado e alongamento vertical (+20%) para nunca parecer flutuando
                    Quaternion organicTilt = Quaternion.Euler(
                        Random.Range(-14f, 14f),
                        Random.Range(-28f, 28f),
                        Random.Range(-14f, 14f)
                    );

                    // Instancia temporariamente na posição final para medir os Bounds reais da malha já inclinada
                    GameObject obj = Instantiate(prefabObstaculo, posFinal, baseRot * organicTilt);
                    float scaleJitter = Random.Range(0.90f, 1.18f);
                    obj.transform.localScale = new Vector3(
                        obj.transform.localScale.x * scaleJitter,
                        obj.transform.localScale.y * scaleJitter * 1.22f,
                        obj.transform.localScale.z * scaleJitter
                    );

                    // Enterra firmemente a base real da malha (-0.65m abaixo do chão) para ZERO flutuação mesmo inclinado!
                    Renderer[] pillarRenderers = obj.GetComponentsInChildren<Renderer>(true);
                    float lowestMeshY = float.MaxValue;
                    for (int rIdx = 0; rIdx < pillarRenderers.Length; rIdx++)
                    {
                        Renderer pr = pillarRenderers[rIdx];
                        if (pr == null || !pr.enabled || pr is ParticleSystemRenderer) continue;
                        if (pr.bounds.min.y < lowestMeshY) lowestMeshY = pr.bounds.min.y;
                    }
                    if (lowestMeshY < float.MaxValue)
                    {
                        float desiredBottomY = groundY - 0.65f;
                        posFinal.y += (desiredBottomY - lowestMeshY);
                    }
                    else
                    {
                        posFinal.y = groundY - 0.65f;
                    }

                    posicoesFinais[i] = posFinal;
                    Vector3 posSubsoloAjustada = posFinal + (Vector3.down * (profundidadeSpawn + 1.0f));
                    obj.transform.position = posSubsoloAjustada;

                    objetosCriados.Add(obj.transform);
                    activePrisonObjects.Add(obj);

                    // Efeito visual de terra/cristal estourando do chão na base
                    SpawnEruptionDustFX(new Vector3(posFinal.x, groundY + 0.08f, posFinal.z), corMarca);

                    // Agenda retorno suave para dentro do chão em vez de desaparecer num estalo
                    PillarRetractBehaviour retract = obj.GetComponent<PillarRetractBehaviour>() ?? obj.AddComponent<PillarRetractBehaviour>();
                    retract.ScheduleRetract(tempoVidaPrisao, profundidadeSpawn + 1.8f, 0.55f);
                }
            }

            BossController.TriggerCameraShake(0.24f, 0.13f);
            yield return StartCoroutine(ErguerObjetosDoChao(objetosCriados, posicoesFinais));

            // Mantém o Boss congelado até a animação de conjuração finalizar
            yield return new WaitForSeconds(0.65f);
        }
        finally
        {
            for (int i = 0; i < marcasTelegraph.Count; i++)
            {
                if (marcasTelegraph[i] != null) Destroy(marcasTelegraph[i]);
            }

            if (agent != null && agent.enabled && agent.isOnNavMesh && bossController != null && bossController.CanInitiateAction && !bossController.OverrideMovement)
                agent.isStopped = false;

            atacando = false;
        }
    }

    private List<Vector3> GerarPosicoesFormacao(FormacaoPrisao formacao, Vector3 centro, float raio, bool formatoQuadrado)
    {
        List<Vector3> pts = new List<Vector3>();
        Vector3 forwardRef = playerTransform != null ? (playerTransform.position - transform.position) : transform.forward;
        forwardRef.y = 0f;
        if (forwardRef.sqrMagnitude < 0.01f) forwardRef = Vector3.forward;
        forwardRef.Normalize();
        Vector3 rightRef = Vector3.Cross(Vector3.up, forwardRef).normalized;
        float baseAngleOffset = Random.Range(0f, Mathf.PI * 2f);

        switch (formacao)
        {
            case FormacaoPrisao.CirculoOrganico:
            {
                int qtd = Random.Range(7, 9);
                for (int i = 0; i < qtd; i++)
                {
                    float ang = baseAngleOffset + (i * Mathf.PI * 2f / qtd) + Random.Range(-0.14f, 0.14f);
                    float r = raio * Random.Range(0.92f, 1.18f);
                    pts.Add(centro + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r);
                }
                break;
            }
            case FormacaoPrisao.MeiaLuaFrontal:
            {
                // Ferradura/arco fechando a frente ou lado de fuga do player
                int qtd = 7;
                float arcRad = 215f * Mathf.Deg2Rad;
                float startAng = Mathf.Atan2(forwardRef.z, forwardRef.x) - arcRad * 0.5f + Random.Range(-0.4f, 0.4f);
                for (int i = 0; i < qtd; i++)
                {
                    float t = qtd > 1 ? (float)i / (qtd - 1) : 0.5f;
                    float ang = startAng + t * arcRad;
                    float r = raio * Random.Range(0.95f, 1.12f);
                    pts.Add(centro + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r);
                }
                break;
            }
            case FormacaoPrisao.CorredorDuplo:
            {
                // Duas paredes paralelas criando um corredor estreito ao redor do player
                float halfWidth = Mathf.Max(2.2f, raio * 0.85f);
                float spacing = 1.65f;
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int i = -1; i <= 2; i++)
                    {
                        float along = (i - 0.5f) * spacing + Random.Range(-0.2f, 0.2f);
                        float lateral = side * halfWidth + Random.Range(-0.2f, 0.2f);
                        pts.Add(centro + forwardRef * along + rightRef * lateral);
                    }
                }
                break;
            }
            case FormacaoPrisao.TrianguloFechado:
            {
                // 3 vértices + pontos médios formando uma jaula triangular rotacionada aleatoriamente
                float rTri = raio * 1.25f;
                Vector3[] v = new Vector3[3];
                for (int k = 0; k < 3; k++)
                {
                    float ang = baseAngleOffset + k * (Mathf.PI * 2f / 3f);
                    v[k] = centro + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * rTri;
                }
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = v[k];
                    Vector3 b = v[(k + 1) % 3];
                    pts.Add(a);
                    pts.Add(Vector3.Lerp(a, b, 0.5f));
                }
                break;
            }
            case FormacaoPrisao.EstrelaAlternada:
            {
                // 8 pilares alternando entre raio interno e externo para dificultar linha reta
                int qtd = 8;
                for (int i = 0; i < qtd; i++)
                {
                    float ang = baseAngleOffset + (i * Mathf.PI * 2f / qtd);
                    float r = (i % 2 == 0) ? (raio * 0.90f) : (raio * 1.45f);
                    pts.Add(centro + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r);
                }
                break;
            }
            case FormacaoPrisao.ClusterDisperso:
            default:
            {
                // Pilares semi-aleatórios fechando rotas próximas sem encavalar nem nascer em cima do player
                int alvoQtd = formatoQuadrado ? 8 : 7;
                int tentativas = 0;
                while (pts.Count < alvoQtd && tentativas < 90)
                {
                    tentativas++;
                    float ang = Random.Range(0f, Mathf.PI * 2f);
                    float r = Random.Range(Mathf.Max(2.1f, raio * 0.78f), raio * 1.70f);
                    Vector3 cand = centro + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r;

                    bool muitoPerto = false;
                    for (int j = 0; j < pts.Count; j++)
                    {
                        if (Vector3.Distance(pts[j], cand) < 1.85f) { muitoPerto = true; break; }
                    }
                    if (!muitoPerto) pts.Add(cand);
                }
                break;
            }
        }

        // Aplica "roughness" orgânica a todos os pontos (como se o Boss tentasse cercar o player de forma bruta e imperfeita)
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 jitter = new Vector3(Random.Range(-0.65f, 0.65f), 0f, Random.Range(-0.65f, 0.65f));
            pts[i] += jitter;
        }

        // Adiciona 2 a 3 pilares desgarrados/irregulares próximos ao cerco (reforçando o visual rough/selvagem tentando prender)
        int extrasRough = Random.Range(2, 4);
        for (int e = 0; e < extrasRough; e++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float rExtra = Random.Range(raio * 1.15f, raio * 1.65f);
            Vector3 cand = centro + new Vector3(Mathf.Cos(ang) * rExtra, 0f, Mathf.Sin(ang) * rExtra);
            bool perto = false;
            for (int j = 0; j < pts.Count; j++)
            {
                if (Vector3.Distance(pts[j], cand) < 2.0f) { perto = true; break; }
            }
            if (!perto) pts.Add(cand);
        }

        // Garante que nenhum pilar nasça em cima do player, dentro do Casulo ou fora do NavMesh
        for (int i = pts.Count - 1; i >= 0; i--)
        {
            Vector3 flatBoss = new Vector3(transform.position.x, 0f, transform.position.z);
            Vector3 flatPt = new Vector3(pts[i].x, 0f, pts[i].z);
            if (Vector3.Distance(flatBoss, flatPt) < 3.6f)
            {
                pts.RemoveAt(i);
                continue;
            }
            if (playerTransform != null)
            {
                Vector3 flatPlayer = new Vector3(playerTransform.position.x, 0f, playerTransform.position.z);
                if (Vector3.Distance(flatPlayer, flatPt) < 1.85f)
                {
                    pts.RemoveAt(i);
                    continue;
                }
            }
            if (NavMesh.SamplePosition(pts[i], out NavMeshHit navHit, 3.0f, NavMesh.AllAreas))
            {
                pts[i] = navHit.position;
            }
        }

        return pts;
    }

    /// <summary>
    /// Hook mantido para compatibilidade com BossController ao acertar Stun na Fase 1.
    /// </summary>
    public void ExecutarComboPunicaoStun(Vector3 stunPos)
    {
        if (!phase1Ativa) return;
    }

    private static float ResolveGroundY(Vector3 pos, float fallbackY)
    {
        if (Physics.Raycast(new Vector3(pos.x, fallbackY + 3.0f, pos.z), Vector3.down, out RaycastHit hit, 10.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!hit.collider.CompareTag("Player") && !hit.collider.CompareTag("Enemy"))
                return hit.point.y;
        }
        return fallbackY;
    }

    private GameObject CriarMarcaErupcaoChao(Vector3 worldPos, Color cor)
    {
        GameObject mark = new GameObject("VFX_PillarGroundTelegraph");
        mark.transform.position = worldPos;

        LineRenderer lr = mark.AddComponent<LineRenderer>();
        lr.positionCount = 24;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.startWidth = 0.14f;
        lr.endWidth = 0.14f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = cor;
        lr.endColor = new Color(cor.r, cor.g, cor.b, cor.a * 0.85f);

        float r = 0.88f;
        for (int i = 0; i < 24; i++)
        {
            float a = (i / 24f) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
        }

        // Partículas sutis subindo do chão na marcação
        ParticleSystem ps = mark.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 0.55f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
        main.startColor = new ParticleSystem.MinMaxGradient(cor, Color.white);
        var emission = ps.emission;
        emission.rateOverTime = 24f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.65f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var pr = mark.GetComponent<ParticleSystemRenderer>();
        if (pr != null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            pr.material = new Material(s);
        }
        ps.Play();

        return mark;
    }

    private void SpawnEruptionDustFX(Vector3 groundPos, Color tint)
    {
        GameObject fx = new GameObject("VFX_PillarEruptDust");
        fx.transform.position = groundPos;

        ParticleSystem ps = fx.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 0.40f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
        main.gravityModifier = 1.4f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(tint, new Color(0.75f, 0.72f, 0.80f, 0.75f));

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 10, 15) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.55f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var pr = fx.GetComponent<ParticleSystemRenderer>();
        if (pr != null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            pr.material = new Material(s);
        }

        ps.Play();
        Destroy(fx, 0.9f);
    }

    private IEnumerator ErguerObjetosDoChao(List<Transform> objetos, List<Vector3> posicoesFinais)
    {
        float tempoDecorrido = 0f;
        List<Vector3> posicoesIniciais = new List<Vector3>();

        foreach (var obj in objetos)
        {
            if (obj != null) posicoesIniciais.Add(obj.position);
            else posicoesIniciais.Add(Vector3.zero);
        }

        while (tempoDecorrido < tempoEmergindo)
        {
            tempoDecorrido += Time.deltaTime;

            float t = Mathf.Clamp01(tempoDecorrido / tempoEmergindo);
            float curvaSobeSutil = Mathf.Sin(t * Mathf.PI * 0.5f);

            for (int i = 0; i < objetos.Count; i++)
            {
                if (objetos[i] != null)
                {
                    objetos[i].position = Vector3.Lerp(posicoesIniciais[i], posicoesFinais[i], curvaSobeSutil);
                }
            }
            yield return null;
        }
    }

    // =====================================================
    // IA DE FUGA (KITING)
    // =====================================================
    private IEnumerator RecuarDoPlayer()
    {
        if (bossController != null && (bossController.IsStunned || bossController.IsDead)) yield break;

        if (bossController != null) bossController.OverrideMovement = true;

        try
        {
            atacando = true;

            Vector3 direcaoOposta = (transform.position - (playerTransform != null ? playerTransform.position : transform.position)).normalized;
            direcaoOposta.y = 0;

            if (direcaoOposta.sqrMagnitude < 0.1f) direcaoOposta = transform.forward;

            Vector3 pontoDeFuga = transform.position + (direcaoOposta * distanciaRecuo);

            NavMeshHit hit;
            if (NavMesh.SamplePosition(pontoDeFuga, out hit, 10f, NavMesh.AllAreas))
            {
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                    agent.SetDestination(hit.position);
                }

                yield return null;

                float tempoCorrendo = 0f;
                
                while (agent != null && agent.enabled && agent.isOnNavMesh && (agent.pathPending || agent.remainingDistance > 1.5f))
                {
                    tempoCorrendo += Time.deltaTime;

                    if (animator != null) animator.SetFloat("Speed", agent.velocity.magnitude);

                    if (tempoCorrendo > 2.5f || (tempoCorrendo > 0.5f && agent.velocity.sqrMagnitude < 0.1f)) 
                    {
                        Debug.Log("[Fase 1] Boss desistiu de fugir (travou ou demorou).");
                        break; 
                    }
                    
                    yield return null;
                }
            }

            if (agent != null && agent.enabled && agent.isOnNavMesh)
                agent.isStopped = false;
            if (animator != null) animator.SetFloat("Speed", 0f);
            
            if (playerTransform != null)
            {
                Vector3 olharPlayer = (playerTransform.position - transform.position).normalized;
                olharPlayer.y = 0;
                if (olharPlayer.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.LookRotation(olharPlayer);
            }
        }
        finally 
        {
            if (bossController != null) bossController.OverrideMovement = false;
            atacando = false; 
        }
    }

    public void RevidarAtaque()
    {
        if (phase1Ativa && !atacando && bossController != null && !bossController.IsStunned && !bossController.IsDead)
        {
            if (ExistemPilaresNaCena()) return;

            if (Random.Range(0, 2) == 0)
                StartCoroutine(Ataque_Prisao(pilarPrefab, false));
            else
                StartCoroutine(Ataque_Prisao(espinhoPrefab, true));
        }
    }

    /// <summary>
    /// Invoca uma prisão de pilares forçadamente, independente da fase ativa.
    /// Chamado pela BossPhase2_Refraction ou combos da IA.
    /// </summary>
    public void InvocarPrisaoForado()
    {
        InvocarPrisaoForcado(false);
    }

    public bool InvocarPrisaoForcado(bool bypassActionCheck = false, bool forceClearOld = false)
    {
        if (atacando && !forceClearOld) return false;
        if (!bypassActionCheck && (bossController == null || !bossController.CanInitiateAction)) return false;
        if (!forceClearOld && ExistemPilaresNaCena()) return false;

#if UNITY_EDITOR
        if (pilarPrefab == null)
            pilarPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/Pilar_Cristal_Base.prefab");
        if (espinhoPrefab == null)
            espinhoPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/Espinhos_Cristal.prefab");
#endif
        if (pilarPrefab == null) pilarPrefab = Resources.Load<GameObject>("Pilar_Cristal_Base") ?? Resources.Load<GameObject>("Enemies/Boss/Pilar_Cristal_Base");
        if (espinhoPrefab == null) espinhoPrefab = Resources.Load<GameObject>("Espinhos_Cristal") ?? Resources.Load<GameObject>("Enemies/Boss/Espinhos_Cristal");

        // Sorteia entre pilares ou espinhos
        if (pilarPrefab != null || espinhoPrefab != null)
        {
            GameObject prefab = (pilarPrefab != null && espinhoPrefab != null)
                ? (Random.Range(0, 2) == 0 ? pilarPrefab : espinhoPrefab)
                : (pilarPrefab != null ? pilarPrefab : espinhoPrefab);

            if (prefab == null) return false;

            bool quadrado = (prefab == espinhoPrefab);
            StartCoroutine(Ataque_Prisao(prefab, quadrado, bypassPillarsCheck: forceClearOld));
            return true;
        }
        return false;
    }
}
