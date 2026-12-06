using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Controlador do Casulo do Boss (Fase 1 - Mestre do Solo).
///  • 100% a 50% HP: Casulo limpo e fixo no solo.
///  • 50% HP (Mini-Fase dos Orbes): Invoca os Orbes de Geocinese.
///  • Se a arma do player acerta um Orbe:
///      1. O Orbe repele o player imediatamente com Knockback.
///      2. O Orbe se desacopla e é ARREMMASSADO em alta velocidade contra o jogador!
///      3. Explode em Área (AoE) exigindo Dash rápido para esquiva.
///      4. Um novo Orbe é regenerado do solo após 4 segundos.
/// </summary>
[RequireComponent(typeof(DummyHealth))]
public class CristalCasulo : MonoBehaviour
{
    [Header("Estágios Visuais (Malhas 3D)")]
    [Tooltip("Arraste todos os modelos 3D (Meshes) em ordem de estágio (do mais intacto ao mais destruído) aqui!")]
    public Mesh[] malhasVisuais;

    [Header("Configuração de Colisão")]
    [Tooltip("Tamanho/raio do colisor físico para impedir que o player atravesse por dentro do casulo.")]
    public float raioColisor = 0.45f;
    public float alturaColisor = 2.8f;

    [Header("Visual Interno do Boss (Fake Agachado)")]
    [Tooltip("Objeto visual/modelo do Boss agachado visível dentro do casulo transparente.")]
    public GameObject bossInternoModel;
    [Tooltip("Animator do modelo do Boss agachado dentro do casulo.")]
    public Animator bossInternoAnimator;
    [Tooltip("Nome da animação/estado agachado (ex: Crouch, Agachado, Idle).")]
    public string animacaoAgachadaState = "Crouch";

    [Header("Escudo de Geocinese (Ativado a 50% HP)")]
    [Tooltip("Prefab da rocha/cristal que orbita em volta do casulo.")]
    public GameObject rochaOrbitantePrefab;
    public int quantidadeRochasGeocinese = 4;
    [Tooltip("Raio da órbita das rochas ao redor do casulo.")]
    public float raioOrbitaRochas = 4.2f;
    [Tooltip("Altura em que as rochas flutuam em relação ao solo.")]
    public float alturaDoChaoRochas = 2.2f;
    [Tooltip("Velocidade mínima de rotação (Janela LENTA de ataque do player).")]
    public float velocidadeOrbitaMinima = 35f;
    [Tooltip("Velocidade máxima de rotação (Janela RÁPIDA de escudo).")]
    public float velocidadeOrbitaMaxima = 220f;
    [Tooltip("Chance (0 a 1) de um orbe reaparecer sozinho após ser destruído.")]
    [Range(0f, 1f)] public float chanceRegeneracaoOrbe = 0.50f;
    [Tooltip("Tempo de espera (segundos) quando um orbe consegue se regenerar.")]
    public float delayRegeneracaoOrbe = 6.5f;
    [Tooltip("Tempo de respiro (segundos) após TODOS os orbes serem limpos antes de invocar uma nova leva.")]
    public float tempoRecargaOndaOrbes = 11.0f;

    [Header("Efeitos Visuais (VFX)")]
    [Tooltip("Prefab do efeito de impacto ao receber dano.")]
    public GameObject vfxKnockbackPrefab;
    [Tooltip("Prefab do efeito de luz/estilhaçamento no chão durante a destruição")]
    public GameObject vfxMortePrefab;

    private DummyHealth meuHealth; 
    private DummyHealth bossHealth; 
    
    private MeshFilter meuMeshFilter; 
    private MeshCollider meuMeshCollider;
    private Collider meuColisorPrincipal;

    private int indiceAtual = -1;
    private int vidaAnterior;
    private GameObject playerNaCena;
    private bool estaMorto = false;

    // Threshold de Vida (75% HP)
    private bool reacao50Ativada = false;
    private bool ondaOrbesAgendada = false;
    private List<RochaGeocinese> rochasGeocineseInstanciadas = new List<RochaGeocinese>();
    private float anguloOrbitaGlobal = 0f;
    private float velocidadeOrbitaAtual = 60f;

    public float AnguloOrbitaGlobal => anguloOrbitaGlobal;

    private void Awake()
    {
        gameObject.tag = "Enemy";
        meuHealth = GetComponent<DummyHealth>();
        meuMeshFilter = GetComponentInChildren<MeshFilter>();
        if (meuMeshFilter != null)
        {
            meuMeshCollider = meuMeshFilter.GetComponent<MeshCollider>();
        }
        if (meuMeshCollider == null)
        {
            meuMeshCollider = GetComponent<MeshCollider>();
        }

        GarantirColisorFisico();
    }

    private void Start()
    {
        if (meuHealth != null)
        {
            vidaAnterior = meuHealth.CurrentHealth;
            meuHealth.onDeathOverride += IniciarMorte; 
        }

        playerNaCena = GameObject.FindGameObjectWithTag("Player");
        GarantirColisorFisico();

        // Busca automática do modelo visual fake do Boss agachado se não estiver arrastado no Inspector
        if (bossInternoModel == null)
        {
            Transform foundFake = transform.Find("BossInterno") ?? transform.Find("BossFake") ?? transform.Find("Boss_Crouch");
            if (foundFake != null) bossInternoModel = foundFake.gameObject;
        }
        if (bossInternoAnimator == null && bossInternoModel != null)
        {
            bossInternoAnimator = bossInternoModel.GetComponent<Animator>() ?? bossInternoModel.GetComponentInChildren<Animator>();
        }
        if (bossInternoAnimator != null && !string.IsNullOrEmpty(animacaoAgachadaState))
        {
            bossInternoAnimator.applyRootMotion = false;
            bossInternoAnimator.Play(animacaoAgachadaState);
        }

        AtualizarVisual();
    }

    private void Update()
    {
        if (estaMorto) return; 

        AtualizarVisual();
        VerificarDano();

        if (reacao50Ativada)
        {
            float rawWave = (Mathf.Sin(Time.time * 1.0f) + 1f) * 0.5f;
            float smoothWave = Mathf.SmoothStep(0f, 1f, rawWave);
            float minVel = Mathf.Clamp(velocidadeOrbitaMinima, 40f, 95f);
            float maxVel = Mathf.Clamp(velocidadeOrbitaMaxima, 115f, 175f);
            velocidadeOrbitaAtual = Mathf.Lerp(minVel, maxVel, smoothWave);
            anguloOrbitaGlobal = (anguloOrbitaGlobal + velocidadeOrbitaAtual * Time.deltaTime) % 360f;
        }
    }

    private void VerificarDano()
    {
        if (meuHealth == null) return;

        // Auto-sincroniza vidaAnterior para evitar desincronização ao resetar a vida do casulo
        if (vidaAnterior <= 0 || vidaAnterior > meuHealth.maxHealth || meuHealth.CurrentHealth > vidaAnterior)
        {
            vidaAnterior = meuHealth.CurrentHealth;
        }

        if (meuHealth.CurrentHealth < vidaAnterior)
        {
            int danoTomado = vidaAnterior - meuHealth.CurrentHealth;
            
            if (bossHealth == null)
            {
                BossController bossCtrl = GetComponentInParent<BossController>() ?? FindObjectOfType<BossController>();
                if (bossCtrl != null) bossHealth = bossCtrl.GetComponent<DummyHealth>();
            }

            if (bossHealth != null)
            {
                bossHealth.TakeDamage(danoTomado); 
            }

            // Removido o antigo vfxKnockbackPrefab (que instanciava uma Bomb_TEMP explodindo no player ao bater no Casulo!)

            vidaAnterior = meuHealth.CurrentHealth;

            // Verifica threshold de 50% de vida para ativar a mini-fase dos Orbes
            VerificarThresholdsDeVida();
        }
    }

    private void VerificarThresholdsDeVida()
    {
        if (meuHealth == null || meuHealth.maxHealth <= 0) return;

        float pct = (float)meuHealth.CurrentHealth / meuHealth.maxHealth;

        // 50% HP -> Ativa o Escudo de Geocinese (Orbes Orbitantes de Contra-Ataque)
        if (pct <= 0.75f && !reacao50Ativada)
        {
            reacao50Ativada = true;
            Debug.Log("🪨 [CASULO BOSS] Threshold 75% de vida: Mini-Fase dos Orbes de Geocinese Ativada!");
            AtivarEscudoGeocinese();
        }
    }

    /// <summary>
    /// Instancia rochas de cristal do solo que giram como escudo orbital em volta do casulo.
    /// </summary>
    public void AtivarEscudoGeocinese()
    {
        int total = Mathf.Max(1, quantidadeRochasGeocinese);
        for (int i = 0; i < total; i++)
        {
            CriarOuSubstituirOrbe(i);
        }
    }

    private void CriarOuSubstituirOrbe(int slotIndex)
    {
        int totalSlots = Mathf.Max(1, quantidadeRochasGeocinese);
        float offsetAngular = slotIndex * (360f / totalSlots);
        float raioEfetivo = Mathf.Max(3.45f, raioOrbitaRochas);
        float angRad = ((anguloOrbitaGlobal + offsetAngular) % 360f) * Mathf.Deg2Rad;
        Vector3 spawnPos = transform.position + new Vector3(
            Mathf.Cos(angRad) * raioEfetivo,
            Mathf.Clamp(alturaDoChaoRochas, 1.45f, 2.2f),
            Mathf.Sin(angRad) * raioEfetivo
        );

        GameObject objRocha = null;

        if (rochaOrbitantePrefab != null)
        {
            objRocha = Instantiate(rochaOrbitantePrefab, spawnPos, Quaternion.identity);
        }
        else
        {
            // Fallback Procedural de Rocha de Geocinese
            objRocha = GameObject.CreatePrimitive(PrimitiveType.Cube);
            objRocha.name = $"RochaGeocinese_Procedural_{slotIndex}";
            objRocha.transform.position = spawnPos;
            objRocha.transform.localScale = new Vector3(0.8f, 1.4f, 0.8f);

            Renderer r = objRocha.GetComponent<Renderer>();
            if (r != null)
            {
                r.material.color = new Color(0.1f, 0.6f, 0.3f, 1.0f);
            }
        }

        RochaGeocinese rochaScript = objRocha.GetComponent<RochaGeocinese>();
        if (rochaScript == null) rochaScript = objRocha.AddComponent<RochaGeocinese>();

        rochaScript.ConfigurarOrbita(this, offsetAngular, raioEfetivo, alturaDoChaoRochas, velocidadeOrbitaMinima, velocidadeOrbitaMaxima, slotIndex);
        rochasGeocineseInstanciadas.Add(rochaScript);
    }

    /// <summary>
    /// Chamado pelo Orbe quando ele é arremessado e destruído.
    /// Usa chance reduzida de regeneração individual; se todos os orbes forem limpos, dá uma janela de respiro antes da próxima leva.
    /// </summary>
    public void AgendarRegeneracaoDeOrbe(float delaySegundos, int slotIndex = 0)
    {
        if (estaMorto || !reacao50Ativada) return;

        rochasGeocineseInstanciadas.RemoveAll(r => r == null);

        if (Random.value <= chanceRegeneracaoOrbe)
        {
            float delayReal = Mathf.Max(delaySegundos, delayRegeneracaoOrbe);
            StartCoroutine(RotinaRegenerarOrbe(delayReal, slotIndex));
        }
        else if (!ondaOrbesAgendada)
        {
            StartCoroutine(VerificarRecargaOndaOrbes());
        }
    }

    private IEnumerator VerificarRecargaOndaOrbes()
    {
        ondaOrbesAgendada = true;
        // Espera 1 frame para o Destroy(gameObject) do orbe atual concluir
        yield return null;

        rochasGeocineseInstanciadas.RemoveAll(r => r == null);
        if (rochasGeocineseInstanciadas.Count > 0)
        {
            ondaOrbesAgendada = false;
            yield break;
        }

        // Todos os orbes foram limpos: janela justa de ataque no Casulo antes de invocar novos orbes
        yield return new WaitForSeconds(tempoRecargaOndaOrbes);
        ondaOrbesAgendada = false;

        if (!estaMorto && reacao50Ativada)
        {
            rochasGeocineseInstanciadas.RemoveAll(r => r == null);
            if (rochasGeocineseInstanciadas.Count == 0)
            {
                AtivarEscudoGeocinese();
            }
        }
    }

    private IEnumerator RotinaRegenerarOrbe(float delaySegundos, int slotIndex)
    {
        yield return new WaitForSeconds(delaySegundos);
        if (!estaMorto && reacao50Ativada)
        {
            CriarOuSubstituirOrbe(slotIndex);
        }
    }

    public void DestruirEscudoGeocinese()
    {
        foreach (RochaGeocinese r in rochasGeocineseInstanciadas)
        {
            if (r != null && r.gameObject != null) Destroy(r.gameObject);
        }
        rochasGeocineseInstanciadas.Clear();
    }

    private void GarantirColisorFisico()
    {
        // Respeita e preserva o colisor original configurado no prefab Teste_casulo (ex: BoxCollider fixed)
        Collider existingCol = GetComponent<Collider>();
        if (existingCol != null)
        {
            meuColisorPrincipal = existingCol;
            Debug.Log($"[CristalCasulo] 🛡️ Preservado colisor original do prefab Teste_casulo: {existingCol.GetType().Name}");
            return;
        }

        // Fallback: Se não houver nenhum colisor no prefab, adiciona um CapsuleCollider padrão
        CapsuleCollider rootCapsule = gameObject.AddComponent<CapsuleCollider>();
        rootCapsule.radius = 1.8f;
        rootCapsule.height = 3.5f;
        rootCapsule.center = new Vector3(0f, 1.75f, 0f);
        rootCapsule.isTrigger = false;
        meuColisorPrincipal = rootCapsule;
    }

    public void Setup(DummyHealth healthDoBoss)
    {
        bossHealth = healthDoBoss;
        if (meuHealth != null)
        {
            vidaAnterior = meuHealth.CurrentHealth;
        }
    }

    private void AtualizarVisual()
    {
        if (meuHealth == null || malhasVisuais == null || malhasVisuais.Length == 0 || meuMeshFilter == null) return;
        if (meuHealth.maxHealth <= 0) return;

        float porcentagemVida = (float)meuHealth.CurrentHealth / meuHealth.maxHealth;
        float danoTomado = 1f - porcentagemVida;
        
        int novoIndice = Mathf.FloorToInt(danoTomado * malhasVisuais.Length);
        novoIndice = Mathf.Clamp(novoIndice, 0, malhasVisuais.Length - 1);

        if (novoIndice != indiceAtual)
        {
            if (malhasVisuais[novoIndice] != null)
            {
                meuMeshFilter.mesh = malhasVisuais[novoIndice];

                if (meuMeshCollider != null)
                {
                    meuMeshCollider.sharedMesh = malhasVisuais[novoIndice];
                    meuMeshCollider.convex = true;
                }
            }
            indiceAtual = novoIndice;
        }
    }

    private void IniciarMorte()
    {
        if (estaMorto) return;
        estaMorto = true;

        DestruirEscudoGeocinese();

        Collider col = GetComponent<Collider>() ?? GetComponentInChildren<Collider>();
        if (col != null) col.enabled = false;

        if (bossInternoModel != null)
        {
            Destroy(bossInternoModel);
        }

        int danoFatal = 0;
        if (meuHealth != null)
        {
            danoFatal = vidaAnterior - meuHealth.CurrentHealth;
            vidaAnterior = meuHealth.CurrentHealth; 
        }
        if (bossHealth != null && danoFatal > 0)
        {
            bossHealth.TakeDamage(danoFatal);
        }

        if (vfxMortePrefab != null)
        {
            Instantiate(vfxMortePrefab, transform.position + Vector3.up * 1.0f, Quaternion.identity);
        }

        // 🍃 Dispara a explosão de folhas e Impact Frame da Vefects na quebra do casulo
        VFXManager.Play(VFXType.CocoonLeavesBurst, transform.position + Vector3.up * 1.5f, Quaternion.identity);
        VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.5f, Quaternion.identity);

        if (meuMeshFilter != null && meuMeshFilter.gameObject != null)
        {
            Destroy(meuMeshFilter.gameObject, 0.2f);
        }
        Destroy(gameObject, 0.3f);
    }
} 