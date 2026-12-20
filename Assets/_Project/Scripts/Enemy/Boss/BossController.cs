using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Controlador central do Boss Cromático — Máquina de Estados (FSM).
///
/// RESPONSABILIDADES:
///   • Gerencia as transições entre fases (Phase1 → Phase2 → Phase3 → Dead)
///   • Controla o NavMeshAgent (perseguição, velocidade por fase)
///   • Monitora o HP via DummyHealth e dispara BossEvents nas transições
///   • Gerencia o estado de Stun (interrompe movimento e ataques)
///   • Executa o ataque melee base (os colegas adicionam ataques específicos por fase)
///
/// COMO OS COLEGAS CONECTAM SUAS FASES:
///   Os colegas NÃO editam este script. Eles criam scripts separados que:
///   1. Se inscrevem em BossEvents.OnPhaseChanged no OnEnable()
///   2. Quando recebem a fase correspondente, ativam sua lógica
///   3. Cancelam a inscrição no OnDisable()
///
/// SETUP NO UNITY:
///   1. Adicione este componente no GameObject do Boss
///   2. O DummyHealth é adicionado automaticamente (RequireComponent)
///   3. Arraste um BossPhaseConfig no campo "phaseConfig"
///   4. Adicione um NavMeshAgent (configurado pelo script no Start)
/// </summary>
[RequireComponent(typeof(DummyHealth))]


public class BossController : MonoBehaviour
{
    // =====================================================
    // ESTADOS DO BOSS
    // =====================================================

    public enum BossState
    {
        Idle,       // Antes do combate iniciar
        Phase1,     // 100% a 70% HP — Mestre do Solo
        Phase2,     // 70% a 35% HP — Refração e Caça Invisível
        Phase3,     // 35% a 0% HP — Núcleo Instável
        Stunned,    // Atordoado (qualquer fase)
        Dead        // Derrotado
    }

    // =====================================================
    // INSPECTOR
    // =====================================================

    [Header("Configuração")]
    [Tooltip("Distância máxima do player em metros para ativar a luta e a barra de vida.")]
    public float detectionDistance = 20f;

    [Tooltip("ScriptableObject com todos os parâmetros de balanceamento.\n" +
             "Crie via Assets → Create → Boss → Boss Phase Config.")]
    public BossPhaseConfig phaseConfig;

    [Header("Referências da Arena")]
    [Tooltip("O selo/barreira que bloqueia a saída da arena.\n" +
             "Será destruído quando o boss morrer.")]
    public GameObject arenaSeal;
    [Tooltip("Prefab opcional da Fenda Pós-Boss (EndlessRiftPortal). Se vazio, gera visual procedural automaticamente.")]
    public GameObject endlessRiftPrefab;
    [Tooltip("Âncora opcional na arena onde a Fenda aparece após a morte do Boss. Se vazio, usa a posição do Boss ajustada ao NavMesh/chão.")]
    public Transform endlessRiftSpawnAnchor;
    private Vector3 bossInitialArenaPos;
    public bool OverrideMovement { get; set; } = false;

    [Header("Animação")]
    [Tooltip("O Animator do boss. Se nulo, tentará encontrar nos filhos.")]
    public Animator animator;

    [Header("🎨 Múltiplas Fases (Modelos Visuais)")]
    [Tooltip("GameObject do modelo visual da Fase 2 (ex: IdleNovoBoss).")]
    public GameObject visualPhase2;

    [Tooltip("GameObject do modelo visual da Fase 3 (ex: Neutral Idle / Boss Fase 3).")]
    public GameObject visualPhase3;

    [Tooltip("Animator Controller exclusivo da Fase 3 (PHASE3.controller).")]
    public RuntimeAnimatorController phase3AnimatorController;

    [Tooltip("Triggers do Animator a serem sorteados nos ataques corpo a corpo das Fases 1 e 2 (4 ataques: Swipe, Punch, JumpAttack, Stomp).")]
    public string[] meleeAttackTriggers = new string[] { "bossSwipe", "bossPunch", "bossJumpAttack", "bossStomp" };

    [Header("🌸 Fase 3 - Ataques Melee")]
    [Tooltip("Triggers dos ataques corpo a corpo na Fase 3 (Ataque Básico Baixo e Ataque Baixo Uppercut).")]
    public string[] phase3MeleeAttackTriggers = new string[] { "bossLowAttack", "bossUpAttack" };

    [Header("🌱 Fase 3 - Ataques do Serralha (Cuspe Ácido & Salva de Espinhos)")]
    [Tooltip("Dano base estimado do Cuspe Ácido (Serralha).")]
    public int acidSpitDamage = 20;

    [Tooltip("Dano base estimado da Salva de Espinhos (Serralha).")]
    public int thornVolleyDamage = 15;

    [Tooltip("Prefab do projétil de Cuspe Ácido (Serralha).")]
    public GameObject acidSpitProjectilePrefab;

    [Tooltip("Prefab do projétil de Espinho / Salva de Espinhos (Serralha).")]
    public GameObject thornVolleyProjectilePrefab;

    [Tooltip("Ponto de spawn dos projéteis da Fase 3 (ex: boca/flor do modelo).")]
    public Transform phase3ProjectileSpawnPoint;

    // Callbacks / Eventos públicos para o Serralha plugar seus scripts externos
    public System.Action OnAcidSpitTriggered;
    public System.Action OnThornVolleyTriggered;

    [Tooltip("Triggers do Animator a serem sorteados nos ataques de Magia/Spell (visível ou invisível).")]
    public string[] spellAttackTriggers = new string[] { "Spell", "bossSpell", "SimpleCast", "BossSpellWide", "PowerUp" };

    [Header("VFX de Impacto em Área (Stomp & Jump Attack)")]
    [Tooltip("Objeto de VFX de Pisada (Stomp) pré-posicionado como filho no Prefab do Boss.")]
    public GameObject stompVFXChildObject;

    [Tooltip("Prefab de VFX de onda de choque no solo para a Pisada (Stomp).")]
    public GameObject vfxStompPrefab;

    [Tooltip("Escala multiplicadora do VFX de Pisada (Padrão: 2.5 para uma pisada gigante e imponente).")]
    public float stompVFXScale = 2.5f;

    [Tooltip("Distância à frente do Boss onde o pé/onda de choque atinge o solo (Padrão: 0.8 metros).")]
    public float stompForwardOffset = 0.8f;

    [Tooltip("Objeto de VFX de Salto (Jump) pré-posicionado como filho no Prefab do Boss.")]
    public GameObject jumpAttackVFXChildObject;

    [Tooltip("Prefab de VFX de impacto explosivo no solo para o Salto Esmagador (Jump Attack).")]
    public GameObject vfxJumpAttackPrefab;

    [Tooltip("Escala multiplicadora do VFX de Salto Esmagador.")]
    public float jumpAttackVFXScale = 2.5f;

    [Header("Hitboxes & Trails das Mãos (Inspector)")]
    [Tooltip("Componente BossHandHitbox da Mão Esquerda.")]
    public BossHandHitbox leftHandHitbox;
    [Tooltip("Componente BossHandHitbox da Mão Direita.")]
    public BossHandHitbox rightHandHitbox;

    [Header("⚔️ Fase 2 — Ajuste Rápido (Swipe / Punch / Giro 360°)")]
    [Tooltip("Desenha a área exata da Hitbox em VERMELHO 3D na tela durante os frames em que o golpe dá dano!")]
    public bool showMeleeHitboxDebug = false;
    [Tooltip("Mostra ou oculta TODAS as marcações/linhas/círculos de telegrafia no chão (desligue para luta mais difícil e orgânica!).")]
    public bool showGroundTelegraphs = false;

    [Space(4)]
    [Tooltip("SWIPE: Segundos até o braço começar a esticar.")]
    [Range(0.0f, 2.5f)] public float swipeArmStretchDelay = 0.29f;
    [Tooltip("SWIPE: Comprimento máximo do braço esticado (1.0 = normal, 3.0 = bem longo).")]
    [Range(1.0f, 5.5f)] public float swipeArmStretchMultiplier = 2.05f;
    [Tooltip("SWIPE: Segundos até sair o VFX e ligar a Hitbox de dano.")]
    [Range(0.05f, 3.0f)] public float swipeVfxAndHitboxDelay = 0.40f;
    [Tooltip("SWIPE: Formato da Hitbox (ConeArc, Rectangle ou Circle).")]
    public BossMeleeHitboxShape swipeHitboxShape = BossMeleeHitboxShape.ConeArc;
    [Tooltip("SWIPE: Alcance em metros da Hitbox.")]
    [Range(2.0f, 12.0f)] public float swipeHitRange = 5.6f;
    [Tooltip("SWIPE: Metade do ângulo frontal quando Formato = ConeArc (graus).")]
    [Range(15f, 120f)] public float swipeHitHalfAngle = 60f;
    [Tooltip("SWIPE: Largura lateral em metros quando Formato = Rectangle.")]
    [Range(1.0f, 8.0f)] public float swipeRectWidth = 3.2f;

    [Space(4)]
    [Tooltip("PUNCH: Segundos até o braço começar a esticar (após puxar o braço pra trás).")]
    [Range(0.0f, 3.0f)] public float punchArmStretchDelay = 0.88f;
    [Tooltip("PUNCH: Comprimento máximo do braço esticado (1.0 = normal, 3.0 = bem longo).")]
    [Range(1.0f, 5.5f)] public float punchArmStretchMultiplier = 2.05f;
    [Tooltip("PUNCH: Segundos até sair o VFX e ligar a Hitbox de dano.")]
    [Range(0.05f, 3.2f)] public float punchVfxAndHitboxDelay = 1.08f;
    [Tooltip("PUNCH: Formato da Hitbox (Rectangle ideal p/ soco reto, ou ConeArc / Circle).")]
    public BossMeleeHitboxShape punchHitboxShape = BossMeleeHitboxShape.Rectangle;
    [Tooltip("PUNCH: Alcance em metros da Hitbox.")]
    [Range(2.0f, 12.0f)] public float punchHitRange = 10.0f;
    [Tooltip("PUNCH: Metade do ângulo frontal quando Formato = ConeArc (graus).")]
    [Range(15f, 120f)] public float punchHitHalfAngle = 52f;
    [Tooltip("PUNCH: Largura lateral em metros quando Formato = Rectangle.")]
    [Range(1.0f, 8.0f)] public float punchRectWidth = 2.4f;

    [Space(4)]
    [Tooltip("GIRO 360°: Segundos até os braços começarem a esticar.")]
    [Range(0.0f, 2.5f)] public float spin360ArmStretchDelay = 0.27f;
    [Tooltip("GIRO 360°: Comprimento máximo dos braços esticados (1.0 = normal, 3.0 = bem longo).")]
    [Range(1.0f, 5.5f)] public float spin360ArmStretchMultiplier = 2.00f;
    [Tooltip("GIRO 360°: Segundos até sair o VFX e ligar a Hitbox 360°.")]
    [Range(0.05f, 2.5f)] public float spin360VfxAndHitboxDelay = 0.48f;
    [Tooltip("GIRO 360°: Formato da Hitbox (Circle padrão, ou ConeArc / Rectangle).")]
    public BossMeleeHitboxShape spin360HitboxShape = BossMeleeHitboxShape.Circle;
    [Tooltip("GIRO 360°: Raio/alcance em metros da Hitbox.")]
    [Range(2.5f, 14.0f)] public float spin360HitRadius = 7.3f;
    [Tooltip("GIRO 360°: Metade do ângulo frontal quando Formato = ConeArc (graus).")]
    [Range(15f, 180f)] public float spin360HitHalfAngle = 90f;
    [Tooltip("GIRO 360°: Largura lateral em metros quando Formato = Rectangle.")]
    [Range(1.0f, 10.0f)] public float spin360RectWidth = 3.8f;

    // Parâmetros avançados mantidos com valores otimizados (ocultos do Inspector para não poluir!)
    [HideInInspector] public bool useInspectorMeleeTiming = true;
    [HideInInspector] public float swipeAnimSpeedWindup = 0.60f;
    [HideInInspector] public float swipeAnimSpeedImpact = 1.05f;
    [HideInInspector] public float swipeTrailDelay = 0.08f;
    [HideInInspector] public float swipeArmStretchDuration = 0.46f;
    [HideInInspector] public float swipeHitboxDuration = 0.28f;
    [HideInInspector] public float swipeRecoveryWindow = 0.65f;

    [HideInInspector] public float punchAnimSpeedWindup = 1.00f;
    [HideInInspector] public float punchAnimSpeedImpact = 1.20f;
    [HideInInspector] public float punchTrailDelay = 0.92f;
    [HideInInspector] public float punchArmStretchDuration = 0.48f;
    [HideInInspector] public float punchHitboxDuration = 0.28f;
    [HideInInspector] public float punchRecoveryWindow = 0.70f;

    [HideInInspector] public float spin360AnimSpeed = 1.00f;
    [HideInInspector] public float spin360TrailDelay = 0.30f;
    [HideInInspector] public float spin360ArmStretchDuration = 0.62f;
    [HideInInspector] public float spin360HitboxDuration = 0.42f;

    [Header("🪝 Fase 2 — Calibração do Grab (Puxão Elástico — SpellStunSimple)")]
    [Tooltip("GRAB: Segundos após iniciar SpellStunSimple até o braço esticar E o chicote/hitbox dispararem JUNTOS.")]
    [Range(0.10f, 3.0f)] public float grabArmStretchDelay = 0.75f;
    [Tooltip("GRAB: Comprimento máximo do braço esticado (1.0 = normal, 3.0 = padrão calibrado).")]
    [Range(1.0f, 8.0f)] public float grabArmStretchMultiplier = 3.00f;
    [HideInInspector] public float grabHitboxDelay = 0.75f;
    [Tooltip("GRAB: Alcance em metros (sobe/desce JUNTOS a marcação no chão, o chicote e a hitbox!).")]
    [Range(3.0f, 24.0f)] public float grabRange = 14.0f;
    [Tooltip("GRAB: Largura lateral em metros (sincronizada 1:1 entre a marcação no chão e a hitbox!).")]
    [Range(0.8f, 6.0f)] public float grabWidth = 2.6f;
    [Tooltip("GRAB: Velocidade da animação SpellStunSimple durante o agarrão.")]
    [Range(0.5f, 2.0f)] public float grabAnimSpeed = 1.15f;
    [Tooltip("GRAB: Qual braço estica e dispara o agarrão (true = Direito, false = Esquerdo).")]
    public bool grabUseRightArm = true;
    [HideInInspector] [SerializeField] private int grabCalibratedDefaultsVersion = 0;

    [Header("💥 Jump Attack & Rajada Star — Calibração")]
    [Tooltip("Raio real em metros do impacto do Jump Attack (alinha anel no chão, escala do VFX e hitbox expansiva 1:1).")]
    [Range(5.0f, 18.0f)] public float jumpAttackRadius = 11.5f;
    [Tooltip("Comprimento visual (em metros) de cada cristal disparado na Rajada Star.")]
    [Range(0.35f, 2.0f)] public float starBarrageCrystalLength = 0.85f;

    [Header("🌺 Fase 3 — Ajuste Rápido (Low Attack / Uppercut)")]
    [Tooltip("FASE 3 LOW: Segundos até o braço começar a esticar (calibrado pela curva de LowBoss2.anim).")]
    [Range(0.0f, 2.5f)] public float p3LowArmStretchDelay = 0.56f;
    [Tooltip("FASE 3 LOW: Duração total (s) do ciclo elástico do braço.")]
    [Range(0.15f, 2.0f)] public float p3LowArmStretchDuration = 0.56f;
    [Tooltip("FASE 3 LOW: Comprimento máximo do braço esticado.")]
    [Range(1.0f, 5.5f)] public float p3LowArmStretchMultiplier = 2.20f;
    [Tooltip("FASE 3 LOW: Braço que estica (0 = Direito, 1 = Esquerdo, 2 = Ambos — padrão 2 pois LowBoss2 varre os dois braços!).")]
    [Range(0, 2)] public int p3LowStretchArmMode = 2;
    [Tooltip("FASE 3 LOW: Velocidade da animação Attack_Low.")]
    [Range(0.5f, 2.0f)] public float p3LowAnimSpeed = 1.0f;
    [Tooltip("FASE 3 LOW: Segundos até sair o VFX e ligar a Hitbox (calibrado com o pico da varredura de LowBoss2.anim).")]
    [Range(0.05f, 3.0f)] public float p3LowVfxAndHitboxDelay = 0.72f;
    [Tooltip("FASE 3 LOW: Formato da Hitbox (ConeArc, Rectangle ou Circle).")]
    public BossMeleeHitboxShape p3LowHitboxShape = BossMeleeHitboxShape.ConeArc;
    [Tooltip("FASE 3 LOW: Alcance em metros da Hitbox.")]
    [Range(2.5f, 14.0f)] public float p3LowHitRange = 6.2f;
    [Tooltip("FASE 3 LOW: Metade do ângulo frontal quando Formato = ConeArc (graus).")]
    [Range(20f, 150f)] public float p3LowHitHalfAngle = 68f;
    [Tooltip("FASE 3 LOW: Largura lateral quando Formato = Rectangle (m).")]
    [Range(1.0f, 8.0f)] public float p3LowRectWidth = 3.4f;

    [Space(4)]
    [Tooltip("FASE 3 UPPERCUT: Segundos até o braço começar a esticar (calibrado pela curva de UpBoss2.anim).")]
    [Range(0.0f, 2.5f)] public float p3UpArmStretchDelay = 0.68f;
    [Tooltip("FASE 3 UPPERCUT: Duração total (s) do ciclo elástico do braço.")]
    [Range(0.15f, 2.0f)] public float p3UpArmStretchDuration = 0.52f;
    [Tooltip("FASE 3 UPPERCUT: Comprimento máximo do braço esticado.")]
    [Range(1.0f, 5.5f)] public float p3UpArmStretchMultiplier = 2.50f;
    [Tooltip("FASE 3 UPPERCUT: Braço que estica (0 = Direito, 1 = Esquerdo, 2 = Ambos).")]
    [Range(0, 2)] public int p3UpStretchArmMode = 0;
    [Tooltip("FASE 3 UPPERCUT: Velocidade da animação Attack_Uppercut.")]
    [Range(0.5f, 2.0f)] public float p3UpAnimSpeed = 1.0f;
    [Tooltip("FASE 3 UPPERCUT: Segundos até sair o VFX e ligar a Hitbox (calibrado com o pico do gancho de UpBoss2.anim).")]
    [Range(0.05f, 3.0f)] public float p3UpVfxAndHitboxDelay = 0.84f;
    [Tooltip("FASE 3 UPPERCUT: Formato da Hitbox (Rectangle ideal p/ chicote reto, ConeArc ou Circle).")]
    public BossMeleeHitboxShape p3UpHitboxShape = BossMeleeHitboxShape.Rectangle;
    [Tooltip("FASE 3 UPPERCUT: Alcance em metros da Hitbox.")]
    [Range(3.0f, 14.0f)] public float p3UpHitRange = 8.4f;
    [Tooltip("FASE 3 UPPERCUT: Metade do ângulo frontal quando Formato = ConeArc (graus).")]
    [Range(15f, 120f)] public float p3UpHitHalfAngle = 35f;
    [Tooltip("FASE 3 UPPERCUT: Largura lateral quando Formato = Rectangle (m).")]
    [Range(1.0f, 8.0f)] public float p3UpRectWidth = 2.5f;

    [HideInInspector] public float p3LowHitboxDuration = 0.28f;
    [HideInInspector] public float p3UpHitboxDuration = 0.28f;

    [Header("⚡ Fase 3 — Bote Tático (Shunpo / Teleporte Anime)")]
    [Tooltip("Número mínimo de saltos de teletransporte em volta do player (entre 2 e 8).")]
    [Range(2, 8)] public int p3TacticalBlinkMinJumps = 2;
    [Tooltip("Número máximo de saltos de teletransporte em volta do player (limite máximo: 8).")]
    [Range(2, 8)] public int p3TacticalBlinkMaxJumps = 8;
    [Tooltip("Leve cooldown (segundos) entre um teletransporte e outro para dar ritmo e leitura anime.")]
    [Range(0.15f, 1.2f)] public float p3TacticalBlinkInterval = 0.42f;
    [Tooltip("Máximo de ataques surpresa durante o Bote Tático normal (escala automaticamente com a qtd. de saltos).")]
    [Range(1, 4)] public int p3TacticalBlinkStrikesNormal = 2;
    [Tooltip("Máximo de ataques surpresa durante o Frenesi.")]
    [Range(1, 4)] public int p3TacticalBlinkStrikesFrenzy = 3;

    [Header("🎯 Inclinação de Ataque no Chão (Opção 1 - Spine Tilt)")]
    [Tooltip("Osso da coluna/peito (Spine/Chest) do seu Rig atual que será inclinado para baixo durante os ataques.")]
    public Transform spineBone;
    [Tooltip("Ângulo de inclinação em graus para baixo durante o golpe (0 = Postura normal ereta).")]
    public float attackTiltAngle = 0.0f;
    [Tooltip("Velocidade de suavização do movimento de inclinação.")]
    public float tiltSmoothSpeed = 12.0f;
    private float currentTilt = 0f;

    [Header("Mímica do Golem (Stun do Céu)")]
    [Tooltip("Prefab do marcador de telegrafagem no chão (se nulo, usa indicador dinâmico).")]
    public GameObject stunMarkerPrefab;

    [Tooltip("Prefab do raio de energia que cai do céu (se nulo, usa StunBeam dinâmico).")]
    public GameObject stunBeamPrefab;

    [Header("Super Ataque (BossSpellWide)")]
    [Tooltip("Prefab do espinho de cristal a ser invocado no chão (se nulo, autodetectará o espinhoPrefab do MestreDoSolo).")]
    public GameObject wideSpinhoPrefab;

    [Tooltip("Prefab fonte da Estrela (Star.prefab) de onde copiamos a ponta de cristal real e o VFX para a Rajada de Cristais.")]
    public GameObject starSpikeSourcePrefab;

    [Tooltip("Dano de cada espinho do BossSpellWide.")]
    public int wideSpikeDamage = 45;

    [Tooltip("Prefab de VFX de estilhaço de cristal opcional ao quebrar os espinhos (se nulo, gerado proceduralmente com alta performance).")]
    public GameObject spikeShatterVFXPrefab;

    [Header("🧪 Cuspida Ácida (Fase 3)")]

    [Tooltip("Prefab da AcidPuddle – fallback se não houver AcidPuddleSpawner na cena.")]
    public GameObject acidPuddlePrefabForSpit;

    [Tooltip("Trigger do Animator no telegraph (cabeça recua). Troque pelo clip de spit quando disponível.")]
    public string acidSpitAnimTrigger = "SimpleCast";

    [Tooltip("Duração do telegraph visual antes de cuspir (segundos).")]
    public float acidSpitTelegraphDuration = 0.8f;

    [Tooltip("Cooldown entre cuspidas ácidas (segundos).")]
    public float acidSpitCooldown = 9f;

    [Tooltip("Força do lançamento (parábola calculada internamente no projétil).")]
    public float acidSpitForce = 15f;

    [Tooltip("Distância mínima para cuspir.")]
    public float acidSpitMinRange = 4.5f;

    [Tooltip("Distância máxima para cuspir.")]
    public float acidSpitMaxRange = 12f;

    [Tooltip("Transform do osso/mão de onde o projétil sai. Se nulo usa chest + forward offset.")]
    public Transform acidSpitLaunchPoint;


    [Header("Sangue Ácido (Invisibilidade)")]
    [Tooltip("Prefab do sangue ácido que pinga no chão durante a invisibilidade.")]
    [SerializeField] private GameObject toxicBloodPrefab;

    [Tooltip("Prefab de partículas de gotejamento instanciado ao sofrer dano enquanto invisível.")]
    [SerializeField] private GameObject drippingParticlePrefab;

    [Tooltip("Intervalo em segundos entre cada gota de sangue ácido.")]
    [SerializeField] private float toxicBloodInterval = 0.4f;

    [Tooltip("Transform posicionado no pé do Boss para spawnar o sangue no chão.")]
    [SerializeField] private Transform footSpawnPoint;

    [Header("🎬 Configurações de VFX & Impact Frame")]
    [Tooltip("Velocidade de reprodução do Impact Frame no PowerUp (padrão 0.5 para efeito cinematográfico lento e estendido).")]
    [Range(0.1f, 5.0f)] public float powerUpImpactFrameSpeed = 0.5f;

    [Header("⚡ Teleporte / Dash Estilo SharpBlur (Alternativa ao Sprint)")]
    [Tooltip("Se ativado, o Boss usará Teleporte com Holograma de Predição (estilo SharpBlur) para surpreender o jogador em vez de correr (Sprint).")]
    public bool enableSharpBlurTeleport = true;

    [Tooltip("Chance (0% a 100%) do Boss escolher teleportar em vez de correr quando estiver à distância.")]
    [Range(0f, 100f)] public float teleportChance = 55f;

    [Tooltip("Cooldown mínimo (segundos) entre um teleporte estilo SharpBlur e outro na Fase 2.")]
    public float teleportCooldown = 6.5f;

    [Tooltip("Tempo de antecipação que o holograma/fantasma fica visível no destino antes do Boss teleportar (padrão: 0.25s).")]
    public float teleportAnticipationTime = 0.25f;

    [Tooltip("Distância de aproximação que o Boss reaparece perto do jogador (padrão: 2.8m).")]
    public float teleportDistanceOffset = 2.8f;

    [Tooltip("Fator de predição do movimento do player (0 = onde ele está, 1 = onde ele estará no reflexo).")]
    [Range(0f, 1f)] public float teleportLeadPrediction = 0.5f;

    [Tooltip("Prefab do Holograma com DashHologram.cs (se nulo, autodetectará hologramPrefab).")]
    public GameObject teleportHologramPrefab;

    [Tooltip("Material translúcido para o holograma do teleporte.")]
    public Material teleportHologramMaterial;

    [Tooltip("Transparência do holograma fantasma (0.1 a 1.0).")]
    [Range(0.1f, 1f)] public float teleportHologramAlpha = 0.6f;

    [Header("UI da Barra de Vida")]
    [Tooltip("Prefab do Canvas da barra de vida do Boss. Se atribuído (ou em Resources/BossHealthBar_Canvas), será instanciado automaticamente no mapa.")]
    public GameObject bossHealthBarPrefab;

    [Header("Configuração de Root Motion")]
    [Tooltip("Ativa a aplicação orgânica de Root Motion durante animações para que passos, socos e a pisada (Stomp) movimentem o Boss sem patinar no lugar.")]
    public bool useRootMotion = false;

    [Header("🔊 SONS DO BOSS CROMÁTICO")]
    [Tooltip("AudioSource responsável por emitir os sons 3D do Boss. Se deixado vazio, será criado/encontrado automaticamente no GameObject.")]
    public AudioSource bossAudioSource;

    [Range(0f, 1f)]
    [Tooltip("Volume mestre dos efeitos sonoros do Boss.")]
    public float bossAudioMasterVolume = 1.0f;

    [Space(6)]
    [Tooltip("Som do impacto da pisada (Stomp).")]
    public AudioClip stompSound;

    [Tooltip("Som do salto e impacto esmagador (Jump Attack).")]
    public AudioClip jumpSound;

    [Tooltip("Som principal de passos / caminhada do Boss.")]
    public AudioClip walkSound;

    [Tooltip("Variações opcionais de passos (se preenchido, sorteia entre eles a cada passo).")]
    public AudioClip[] walkSounds;

    [Tooltip("Som da invocação de pilares de cristal do chão.")]
    public AudioClip pillarSummonSound;

    [Tooltip("Som do super ataque de espinhos 360° (BossSpellWide).")]
    public AudioClip superAttack360Sound;

    [Tooltip("Som de ativação do Power Up (energização/invulnerabilidade).")]
    public AudioClip powerUpSound;

    [Tooltip("Som de ativação da Refração (invisibilidade/camuflagem).")]
    public AudioClip refractionSound;

    [Tooltip("Som da transição de Fase (Fase 1 para Fase 2).")]
    public AudioClip phaseTransition1To2Sound;

    [Tooltip("Som da transição de Fase (Fase 2 para Fase 3).")]
    public AudioClip phaseTransition2To3Sound;

    [Tooltip("Som ao receber dano (Hit / Hurt).")]
    public AudioClip hitSound;

    [Tooltip("Variações opcionais de som de dano (se preenchido, sorteia entre eles ao ser atingido).")]
    public AudioClip[] hitSounds;

    [Tooltip("Som de morte cinematográfica e absorção pela terra.")]
    public AudioClip deathSound;

    [Tooltip("Som do disparo de Cuspe Ácido (Fase 3 - Serralha).")]
    public AudioClip acidSpitSound;

    private float footstepTimer = 0f;
    private float lastHitSoundTime = -1f;

    [Header("Debug & Sandbox")]
    public bool showDebugLog = true;
    [Tooltip("Se ativado, o Boss continua virando em direção ao player mesmo no modo Sandbox de testes.")]
    public bool alwaysFacePlayerInSandbox = true;

    // =====================================================
    // ESTADO PÚBLICO (somente leitura)
    // =====================================================

    /// <summary>Estado atual do boss.</summary>
    public BossState CurrentState { get; private set; } = BossState.Idle;

    /// <summary>Fase numérica atual (1, 2 ou 3). Retorna 0 se Idle/Dead.</summary>
    public int CurrentPhase { get; private set; } = 0;

    /// <summary>Porcentagem de HP atual (0.0 a 1.0).</summary>
    public float HealthPercent => health != null ? (float)health.CurrentHealth / health.maxHealth : 1f;

    /// <summary>True se o boss está atordoado.</summary>
    public bool IsStunned => CurrentState == BossState.Stunned;

    /// <summary>True se o boss está morto.</summary>
    public bool IsDead => CurrentState == BossState.Dead;

    /// <summary>True se a luta já começou.</summary>
    public bool IsFighting => CurrentState != BossState.Idle && CurrentState != BossState.Dead;

    /// <summary>True se o boss está em refração (invisível). Gerenciado externamente pelo Gabriel.</summary>
    public bool IsInvisible { get; private set; } = false;
    public bool IsCastingSpell => isCastingSpell;
    public bool IsRecovering => isRecovering;
    public bool IsInRefractionAmbush => isInRefractionSequence;

    // Telemetria ao vivo para o Painel Sandbox (F8) — mostra o tempo exato do golpe, braço esticando e hitbox ativa!
    public string DebugActiveAttackName { get; private set; } = "---";
    public float DebugAttackElapsed => debugAttackStartTime > 0f && (isAttacking || isCastingSpell) ? (Time.time - debugAttackStartTime) : debugLastAttackDuration;
    public bool DebugIsHitboxLive => Time.time < debugHitboxLiveUntil;
    public bool DebugIsArmStretching
    {
        get
        {
            if (cachedArmStretch == null) cachedArmStretch = GetComponent<BossArmStretch>();
            return cachedArmStretch != null && cachedArmStretch.IsStretching;
        }
    }
    private float debugAttackStartTime = -1f;
    private float debugLastAttackDuration = 0f;
    private float debugHitboxLiveUntil = -1f;
    private BossArmStretch cachedArmStretch;
    private GameObject activeDebugHitboxVisual;
    private Coroutine activeDebugHitboxCoroutine;

    private void BeginDebugAttackTracking(string label)
    {
        DebugActiveAttackName = label;
        debugAttackStartTime = Time.time;
        debugLastAttackDuration = 0f;
    }

    private void EndDebugAttackTracking()
    {
        if (debugAttackStartTime > 0f)
        {
            debugLastAttackDuration = Time.time - debugAttackStartTime;
            debugAttackStartTime = -1f;
        }
    }

    private void ClearDebugHitboxVisual()
    {
        if (activeDebugHitboxCoroutine != null)
        {
            StopCoroutine(activeDebugHitboxCoroutine);
            activeDebugHitboxCoroutine = null;
        }
        if (activeDebugHitboxVisual != null)
        {
            Destroy(activeDebugHitboxVisual);
            activeDebugHitboxVisual = null;
        }
        debugHitboxLiveUntil = -1f;
    }

    /// <summary>
    /// Mostra a área 3D VERMELHA translúcida na Game View no formato EXATO da Hitbox (ConeArc, Rectangle ou Circle)
    /// durante os frames em que o golpe está dando dano — desaparecendo no instante exato em que desliga!
    /// </summary>
    private void ShowDebugHitboxWindow(
        Vector3 groundOrigin,
        Vector3 forwardDir,
        float radius,
        float totalAngleDeg,
        float duration,
        BossMeleeHitboxShape shape = BossMeleeHitboxShape.ConeArc,
        float rectWidth = 2.6f)
    {
        float safeDur = Mathf.Max(0.05f, duration);
        debugHitboxLiveUntil = Time.time + safeDur;

        if (!showMeleeHitboxDebug) return;

        ClearDebugHitboxVisual();
        debugHitboxLiveUntil = Time.time + safeDur;
        activeDebugHitboxCoroutine = StartCoroutine(DebugHitboxVisualRoutine(groundOrigin, forwardDir, radius, totalAngleDeg, safeDur, shape, rectWidth));
    }

    private IEnumerator DebugHitboxVisualRoutine(
        Vector3 groundOrigin,
        Vector3 forwardDir,
        float radius,
        float totalAngleDeg,
        float duration,
        BossMeleeHitboxShape shape,
        float rectWidth)
    {
        forwardDir.y = 0f;
        if (forwardDir.sqrMagnitude < 0.001f) forwardDir = Vector3.forward;
        forwardDir.Normalize();

        GameObject go = new GameObject("DEBUG_BossActiveHitbox3D");
        go.transform.position = new Vector3(groundOrigin.x, groundOrigin.y + 0.16f, groundOrigin.z);
        go.transform.rotation = Quaternion.LookRotation(forwardDir, Vector3.up);
        activeDebugHitboxVisual = go;

        Mesh mesh = new Mesh();
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.startWidth = 0.24f;
        lr.endWidth = 0.24f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;

        if (shape == BossMeleeHitboxShape.Rectangle)
        {
            float halfW = Mathf.Max(0.4f, rectWidth * 0.5f);
            Vector3[] verts = new Vector3[]
            {
                new Vector3(-halfW, 0f, 0f),
                new Vector3( halfW, 0f, 0f),
                new Vector3( halfW, 0f, radius),
                new Vector3(-halfW, 0f, radius)
            };
            mesh.vertices = verts;
            mesh.triangles = new int[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();

            lr.loop = true;
            lr.positionCount = 4;
            for (int i = 0; i < 4; i++) lr.SetPosition(i, verts[i] + Vector3.up * 0.04f);
        }
        else
        {
            bool isFullCircle = (shape == BossMeleeHitboxShape.Circle) || (totalAngleDeg >= 350f);
            int segs = isFullCircle ? 32 : 20;
            float halfAngle = Mathf.Clamp(totalAngleDeg * 0.5f, 5f, 180f);

            Vector3[] verts = new Vector3[segs + 2];
            int[] tris = new int[segs * 3];
            verts[0] = Vector3.zero;

            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float ang = isFullCircle
                    ? (t * 360f) * Mathf.Deg2Rad
                    : Mathf.Lerp(-halfAngle, halfAngle, t) * Mathf.Deg2Rad;
                verts[i + 1] = new Vector3(Mathf.Sin(ang) * radius, 0f, Mathf.Cos(ang) * radius);
                if (i < segs)
                {
                    tris[i * 3 + 0] = 0;
                    tris[i * 3 + 1] = i + 1;
                    tris[i * 3 + 2] = i + 2;
                }
            }
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();

            lr.loop = isFullCircle;
            if (isFullCircle)
            {
                lr.positionCount = segs;
                for (int i = 0; i < segs; i++) lr.SetPosition(i, verts[i + 1] + Vector3.up * 0.04f);
            }
            else
            {
                lr.positionCount = segs + 3;
                lr.SetPosition(0, Vector3.up * 0.04f);
                for (int i = 0; i <= segs; i++) lr.SetPosition(i + 1, verts[i + 1] + Vector3.up * 0.04f);
                lr.SetPosition(segs + 2, Vector3.up * 0.04f);
            }
        }

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        Material mat = null;
        if (sh != null)
        {
            mat = new Material(sh);
            Color fillCol = new Color(1f, 0.08f, 0.12f, 0.36f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", fillCol);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", fillCol);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0); // Double-sided
            mat.renderQueue = 3200;
            mr.sharedMaterial = mat;
        }

        Shader lineSh = Shader.Find("Sprites/Default");
        if (lineSh == null) lineSh = sh;
        Material lineMat = lineSh != null ? new Material(lineSh) : null;
        if (lineMat != null) lr.material = lineMat;
        Color borderCol = new Color(1f, 0.12f, 0.12f, 1f);
        lr.startColor = borderCol;
        lr.endColor = borderCol;

        yield return new WaitForSeconds(duration);

        if (activeDebugHitboxVisual == go) activeDebugHitboxVisual = null;
        Destroy(go);
        Destroy(mesh);
        if (mat != null) Destroy(mat);
        if (lineMat != null) Destroy(lineMat);
        activeDebugHitboxCoroutine = null;
    }

    // =====================================================
    // ESTADO INTERNO
    // =====================================================

    private DummyHealth health;
    public NavMeshAgent agent;
    public Transform playerTransform;

    // Ataque melee e Locomoção
    private float meleeTimer = 0f;
    private float acidSpitTimer = 0f;
    private float nextTeleportAllowedTime = 0f;
    private float endlessSpeedMultiplier = 1f;
    private BossPhase3Modifiers phase3Modifiers;
    private BossPhase1_MestreDoSolo cachedMestreDoSolo;
    private BossPhase2_Refraction cachedRefraction;
    private BossPhase3AcidPuddles cachedPhase3Puddles;
    private Player_WeaponManager cachedPlayerWeaponManager;
    private bool suppressFootGroundAnchor = false;
    private bool phase3VisualsHiddenForBurrow = false;
    private bool phase3SuppressXRay = false;
    private bool phase3IsDodging = false;

    /// <summary>
    /// Verdadeiro sempre que o Boss estiver invisível, morto, submergindo/enterrado (Burrow)
    /// ou oculto entre saltos — usado pelo XRaySilhouetteManager para desligar o X-Ray imediatamente!
    /// </summary>
    public bool ShouldSuppressXRay =>
        IsInvisible ||
        IsDead ||
        phase3SuppressXRay ||
        phase3VisualsHiddenForBurrow;
    private EssenceKamehamehaVFX activeEssenceBeamVfx;
    private GameObject activePhase3TempVfx;
    private static readonly Collider[] sharedAreaOverlapBuf = new Collider[32];
    private static MaterialPropertyBlock sharedSpikeMpb;
    private static Shader cachedDistortionShader;
    private static bool searchedDistortionShader = false;
    private static Material sharedToxicThornMat;
    private static Material sharedAcidChargeOrbMat;
    private Coroutine activeActionCoroutine;
    private Coroutine spellFreezeCoroutine;
    private Coroutine powerUpCoroutine;
    private Coroutine transitionInvulnCoroutine;
    private Coroutine timeDilationCoroutine;
    public bool isAttacking = false;
    private bool isSprinting = false;
    private string lastMeleeAttack = "";
    private float lastStompImpactTime = -10f;
    private float lastJumpImpactTime = -10f;
    private float globalActionCooldownEndTime = 0f;
    public bool IsOnGlobalActionCooldown => Time.time < globalActionCooldownEndTime;
    private bool isInRefractionSequence = false;
    private readonly List<string> recentAttackHistory = new List<string>(3);
    private float closeRangeStayTimer = 0f;
    private float farRangeStayTimer = 0f;
    private float orbitTime;
    private Rigidbody trackedPlayerBody;
    private float nextFastRecoveryTime;
    private float punishWindowEndTime;
    private float phase2SpellCooldownEndTime = 0f;
    private float phase2SpikeLineCooldownEndTime = 0f;
    private float phase2PullCooldownEndTime = 0f;
    private float phase3ThornTimer = 0f;
    private float phase3SporeCooldownEndTime = 0f;
    private float phase3LungeCooldownEndTime = 0f;
    private float phase3RootsCooldownEndTime = 0f;
    private float phase3SmokeCooldownEndTime = 0f;
    private float phase3BreathCooldownEndTime = 0f;
    private float phase3GeyserCooldownEndTime = 0f;
    private float phase3SporeRainCooldownEndTime = 0f;
    private float phase3BurrowCooldownEndTime = 0f;
    private float phase3EssenceBeamCooldownEndTime = 0f;
    private float phase3ChasingRootsCooldownEndTime = 0f;
    private float phase3VineCageCooldownEndTime = 0f;
    private float phase3TauntCooldownEndTime = 0f;
    private float phase3DefensiveReactionCooldownEndTime = 0f;
    private float phase3ActiveBlockWindowEndTime = 0f;
    private bool phase3IsChannelingBurrow = false;
    private int phase3BurrowDamageTaken = 0;
    private bool phase3BurrowWasInterrupted = false;
    private bool phase3IsTaunting = false;
    private int phase3TauntDamageTaken = 0;
    private bool phase3TauntWasInterrupted = false;
    private int phase3TauntEnrageCharges = 0;
    private bool phase3LastBlockWasRight = false;
    private bool nextAcidSpitIsBurst = false;
    private bool phase3FrenzyActivated = false;
    private readonly List<GameObject> phase3FrenzyHandAuraObjs = new List<GameObject>();
    private Light phase3CoreAuraLight;
    public bool IsPhase3FrenzyActive => phase3FrenzyActivated;
    private GameObject poiseBreakAuraObj;
    private bool isSandboxLocomotionTest = false;
    private Coroutine sandboxLocomotionCoroutine;
    private bool isAirborneJumpAttack = false;
    private Transform leftFootBone;
    private Transform rightFootBone;
    private float footBaselineOffsetY = 0.12f;
    private bool hasCalibratedFootBaseline = false;
    private float currentFootGroundOffsetY = 0f;
    private Mesh cachedStarSpikeMesh;
    private Material[] cachedStarSpikeMaterials;
    private Vector3 cachedStarSpikeBaseScale = Vector3.one;
    private GameObject cachedStarTrailPrefabChild;
    [HideInInspector] public List<BossHandHitbox> allHandHitboxes = new List<BossHandHitbox>();
    [HideInInspector] public float lastMeleeHitPlayerTime = -10f;

    public void BeginExternalRefractionAmbush()
    {
        InterruptActiveCombatActions();
        isInRefractionSequence = true;
        isSprinting = false;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    public void EndExternalRefractionAmbush(bool wasBroken)
    {
        isInRefractionSequence = false;
        if (!wasBroken)
        {
            globalActionCooldownEndTime = Time.time + 1.65f;
            meleeTimer = Mathf.Max(meleeTimer, 1.55f);
        }
        if (agent != null && agent.enabled && agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
        {
            agent.isStopped = false;
        }
    }

    public void NotifyPlayerPerfectDodged()
    {
        if (IsDead || IsStunned) return;

        BossPhase2_Refraction refraction = GetComponent<BossPhase2_Refraction>();
        if (refraction != null && refraction.IsAmbushActive)
        {
            refraction.NotifyAmbushPerfectDodged();
            return;
        }

        // Recompensa Dash Perfeito contra qualquer golpe do Boss com dano de Postura!
        if (CurrentPhase >= 2)
        {
            ApplyPoiseDamage(48f);
        }
    }

    public void OnReflectedProjectileHit(int reflectedDamage, Vector3 hitPos)
    {
        if (IsDead) return;
        VFXManager.Play(VFXType.ImpactEyeCandy, hitPos, Quaternion.identity);
        TriggerCameraShake(0.24f, 0.16f);
        if (CurrentPhase >= 2 && !IsStunned)
        {
            ApplyPoiseDamage(Mathf.Max(155f, reflectedDamage * 4.5f));
            if (showDebugLog) Debug.Log($"🛡️ [BOSS REFLECT] Projétil refletido atingiu o Boss! Postura restante: {currentPoise:F0}/{maxPoise:F0}");
        }
    }

    public GameObject SpawnMirrorHuntHologram(Vector3 futurePos, Quaternion futureRot, float lifetime, Color tint, float alpha, bool isDecoy, bool smoothFadeOut = false)
    {
        EnsureHologramAssets();
        GameObject holoObj = teleportHologramPrefab != null
            ? Instantiate(teleportHologramPrefab)
            : new GameObject(isDecoy ? "Boss_DecoyMirror" : "Boss_RealMirror");

        DashHologram holoScript = holoObj.GetComponent<DashHologram>();
        if (holoScript == null) holoScript = holoObj.AddComponent<DashHologram>();

        Transform visualTarget = transform;
        if (visualPhase3 != null && visualPhase3.activeSelf) visualTarget = visualPhase3.transform;
        else if (visualPhase2 != null && visualPhase2.activeSelf) visualTarget = visualPhase2.transform;

        if (holoScript != null && teleportHologramMaterial != null)
        {
            holoScript.Init(visualTarget, futurePos, futureRot, lifetime, teleportHologramMaterial, alpha, tint, isDecoy, smoothFadeOut);
        }
        return holoObj;
    }

    public void SpawnPublicMeleeArcVFX(float radius, float totalAngleDeg, Color color)
    {
        SpawnBossMeleeArcVFX(radius, totalAngleDeg, color);
    }

    private void RecordAttackChoice(string attackId)
    {
        if (string.IsNullOrEmpty(attackId)) return;
        recentAttackHistory.Add(attackId);
        if (recentAttackHistory.Count > 2) recentAttackHistory.RemoveAt(0);
    }

    private bool WasRecentlyUsed(string attackId)
    {
        return recentAttackHistory.Count > 0 && recentAttackHistory[recentAttackHistory.Count - 1] == attackId;
    }

    [Header("🔊 Áudio do Boss")]
    public BossAudio bossAudio;

    public void DesativarTodosOsTrails()
    {
        foreach (BossHandHitbox hb in allHandHitboxes)
        {
            if (hb != null) hb.DisableHitbox();
        }
    }

    public void DisableAllHitboxes()
    {
        DesativarTodosOsTrails();
    }

    public void EnableMeleeHitboxBothHands(float duration, int attackDamage = 35, float pushForce = 15f)
    {
        foreach (BossHandHitbox hb in allHandHitboxes)
        {
            if (hb != null) hb.EnableHitbox(duration, attackDamage, pushForce);
        }
    }

    // Stun
    private BossState stateBeforeStun;
    private Coroutine stunCoroutine;

    // Cache do HP anterior para detectar mudanças
    private int lastCheckedHP;

    // Sangue ácido — timer iniciado positivo para nunca spawnar no primeiro frame
    private float toxicBloodTimer = 2f;

    /// <summary>
    /// Limpa e Sanitiza todos os Colisores do Boss:
    ///  • Garante que APENAS o CapsuleCollider principal da raiz (raio 0.45m, altura 2.8m) seja sólido.
    ///  • Converte TODOS os colisores nos objetos filhos (MeshColliders de FBX, Casulo, Hitboxes) para isTrigger = true!
    ///  • Elimina a barreira invisível gigante que impedia o player de se aproximar.
    /// </summary>
    [ContextMenu("🧹 Purge & Fix Extra Boss Colliders")]
    public void SanitizeBossColliders()
    {
        CapsuleCollider rootCapsule = GetComponent<CapsuleCollider>();
        if (rootCapsule == null)
        {
            rootCapsule = gameObject.AddComponent<CapsuleCollider>();
        }

        rootCapsule.isTrigger = false;
        rootCapsule.radius = 0.45f;
        rootCapsule.height = 2.8f;
        rootCapsule.center = new Vector3(0f, 1.4f, 0f);

        // Varre e sanitiza todos os colisores nos filhos
        Collider[] allChildColliders = GetComponentsInChildren<Collider>(true);
        foreach (Collider col in allChildColliders)
        {
            if (col != rootCapsule)
            {
                if (col is MeshCollider mc)
                {
                    mc.convex = true;
                }
                col.isTrigger = true;
            }
        }

        DebugListAllColliders();
    }

    [ContextMenu("🔍 List All Boss Colliders")]
    public void DebugListAllColliders()
    {
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        Debug.Log($"<color=cyan>=== 🔍 DIAGNÓSTICO DE COLISORES DO BOSS ({colliders.Length} ENCONTRADOS) ===</color>");

        foreach (Collider col in colliders)
        {
            string path = GetGameObjectPath(col.gameObject);
            bool isRoot = col.gameObject == gameObject;
            string status = col.isTrigger ? "<color=green>[TRIGGER - OK]</color>" : "<color=red>⚠️ [SÓLIDO - PODE BLOQUEAR FISICAMENTE!]</color>";

            string info = "";
            if (col is CapsuleCollider cc) info = $"CapsuleCollider (Raio: {cc.radius:F2}, Altura: {cc.height:F2})";
            else if (col is SphereCollider sc) info = $"SphereCollider (Raio: {sc.radius:F2})";
            else if (col is BoxCollider bc) info = $"BoxCollider (Tamanho: {bc.size})";
            else if (col is MeshCollider mc) info = $"MeshCollider (Convex: {mc.convex})";
            else info = col.GetType().Name;

            Debug.Log($"👾 Objeto: <b>{col.gameObject.name}</b> | {status} | Tipo: {info} | Caminho: <i>{path}</i>");
        }
    }

    private string GetGameObjectPath(GameObject obj)
    {
        string path = obj.name;
        Transform curr = obj.transform.parent;
        while (curr != null)
        {
            path = curr.name + "/" + path;
            curr = curr.parent;
        }
        return path;
    }

    // Instância viva do sistema de partículas de gotejamento (dripping contínuo durante refração)
    private ParticleSystem drippingInstance;

    // =====================================================
    // UNITY LIFECYCLE
    // =====================================================

    void OnDisable()
    {
        if (skyStunMarker != null || skyStunVfx != null) InterruptActiveCombatActions();
        // Se o Boss já está morto, a Tela de Vitória assumiu. Não despause o jogo!
        if (CurrentState == BossState.Dead) return;

        RestoreTimeScaleIfNotPaused();
    }

    private static void RestoreTimeScaleIfNotPaused()
    {
        // Só restaura timeScale se o jogo não estiver pausado (timeScale == 0)
        if (Time.timeScale > 0.001f && Time.timeScale < 1.0f)
        {
            Time.timeScale = 1.0f;
            Time.fixedDeltaTime = 0.02f;
        }
    }

    private void OnValidate()
    {
        if (bossAudioSource == null) bossAudioSource = GetComponent<AudioSource>();
    }

    void Awake()
    {
        health = GetComponent<DummyHealth>();
        agent = GetComponent<NavMeshAgent>();

        if (bossAudioSource == null)
        {
            bossAudioSource = GetComponent<AudioSource>();
            if (bossAudioSource == null)
            {
                bossAudioSource = gameObject.AddComponent<AudioSource>();
                bossAudioSource.spatialBlend = 1f;
                bossAudioSource.minDistance = 5f;
                bossAudioSource.maxDistance = 35f;
                bossAudioSource.rolloffMode = AudioRolloffMode.Linear;
            }
        }

        // Rigidbody do Boss: Cinemático e com todas as posições travadas para o player NUNCA conseguir empurrá-lo
        Rigidbody rbBoss = GetComponent<Rigidbody>();
        if (rbBoss != null)
        {
            rbBoss.isKinematic = true;
            rbBoss.mass = 5000f;
            rbBoss.constraints = RigidbodyConstraints.FreezeAll;
        }

        if (agent != null)
        {
            agent.avoidancePriority = 0; // Prioridade máxima: outros agentes e o player contornam o Boss
        }

        // Garante que o Spawner de Mobs, Modificadores e Poças Ácidas da Fase 3 estejam ativos
        var mobSpawner = GetComponent<BossPhase1_MobSpawner>();
        if (mobSpawner != null) mobSpawner.enabled = true;
        cachedMestreDoSolo = GetComponent<BossPhase1_MestreDoSolo>();
        phase3Modifiers = GetComponent<BossPhase3Modifiers>();
        if (phase3Modifiers != null) phase3Modifiers.enabled = true;

        cachedPhase3Puddles = GetComponent<BossPhase3AcidPuddles>();
        if (cachedPhase3Puddles == null)
        {
            cachedPhase3Puddles = gameObject.AddComponent<BossPhase3AcidPuddles>();
        }
        if (cachedPhase3Puddles.acidPuddlePrefab == null && acidPuddlePrefabForSpit != null)
        {
            cachedPhase3Puddles.acidPuddlePrefab = acidPuddlePrefabForSpit;
        }

        // Sanitiza colisores: Garante que APENAS o CapsuleCollider raiz (raio 0.45m) seja sólido
        SanitizeBossColliders();

        // Auto-detecta os modelos visuais da Fase 2 e Fase 3 se não estiverem atribuídos no Inspector
        if (visualPhase2 == null)
        {
            Transform t2 = transform.Find("Phase 2") ?? transform.Find("IdleNovoBoss") ?? transform.Find("Orc Idle");
            if (t2 != null) visualPhase2 = t2.gameObject;
        }

        if (visualPhase3 == null)
        {
            Transform t3 = transform.Find("Phase 3") ?? transform.Find("Neutral Idle") ?? transform.Find("Fase3") ?? transform.Find("Visual_Phase3") ?? transform.Find("Boss_Fase3");
            if (t3 != null) visualPhase3 = t3.gameObject;
        }

#if UNITY_EDITOR
        if (phase3AnimatorController == null)
        {
            phase3AnimatorController = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Enemies/Boss/Fase3/PHASE3.controller");
        }
#endif

        // Garante que no início apenas o modelo da fase correta esteja ativo
        if (bossAudio == null)
            bossAudio = GetComponent<BossAudio>() ?? GetComponentInChildren<BossAudio>() ?? gameObject.AddComponent<BossAudio>();

        if (visualPhase3 != null && CurrentPhase < 3)
        {
            visualPhase3.SetActive(false);
        }
        if (visualPhase2 != null && CurrentPhase < 3)
        {
            visualPhase2.SetActive(true);
        }

        // Auto-conecta o componente Animator presente no modelo filho ativo
        if (animator == null)
        {
            if (visualPhase2 != null && visualPhase2.activeInHierarchy)
                animator = visualPhase2.GetComponentInChildren<Animator>(true);
            else if (visualPhase3 != null && visualPhase3.activeInHierarchy)
                animator = visualPhase3.GetComponentInChildren<Animator>(true);
            else
                animator = GetComponentInChildren<Animator>(true);
        }

        if (animator != null)
        {
            useRootMotion = false; // NUNCA usa Root Motion no Boss (evita andar/deslizar durante Stomp/golpes!)
            animator.applyRootMotion = false;

            if (animator.GetComponent<BossAnimationEvents>() == null)
            {
                animator.gameObject.AddComponent<BossAnimationEvents>();
            }
        }

#if UNITY_EDITOR
        if (animator != null && animator.runtimeAnimatorController == null)
        {
            animator.runtimeAnimatorController = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Enemies/Boss/BossAnimation.controller");
        }

        if (toxicBloodPrefab == null)
        {
            toxicBloodPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/ToxicBlood.prefab");
        }

        if (bossHealthBarPrefab == null)
        {
            bossHealthBarPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/Canvas-Boss.prefab");
        }
#endif

        if (bossHealthBarPrefab == null)
        {
            bossHealthBarPrefab = Resources.Load<GameObject>("BossHealthBar_Canvas")
                            ?? Resources.Load<GameObject>("Canvas-Boss")
                            ?? Resources.Load<GameObject>("UI/BossHealthBar_Canvas");
        }

#if UNITY_EDITOR
        if (drippingParticlePrefab == null)
        {
            drippingParticlePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/BossDrippingFX.prefab");
        }

        if (spikeShatterVFXPrefab == null)
        {
            spikeShatterVFXPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Hovl Studio/Magic effects pack/Prefabs/Hits and explosions/Stones hit.prefab")
                                 ?? UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/VFX/Texture Packs/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Impacts/CFXR Hit A (Red).prefab");
        }
#endif

        if (drippingParticlePrefab == null)
        {
            drippingParticlePrefab = Resources.Load<GameObject>("BossDrippingFX")
                                  ?? Resources.Load<GameObject>("Enemies/Boss/BossDrippingFX");
        }

        // Auto-detecta o osso/transform do pé (footSpawnPoint) criado pelo Matheus
        if (footSpawnPoint == null)
        {
            Transform[] allTransforms = GetComponentsInChildren<Transform>(true);
            foreach (Transform t in allTransforms)
            {
                string nameLower = t.name.ToLower();
                if (nameLower.Contains("foot") || nameLower.Contains("pé") || nameLower.Contains("ankle"))
                {
                    footSpawnPoint = t;
                    break;
                }
            }
        }

        // Auto-detecta o osso da coluna/peito e hitboxes APENAS do modelo visual ativo inicial
        GameObject initialVisualRoot = (visualPhase2 != null && visualPhase2.activeSelf) ? visualPhase2 : gameObject;
        RebindVisualRigReferences(initialVisualRoot);

        cachedRefraction = GetComponent<BossPhase2_Refraction>();
        if (cachedRefraction == null)
        {
            cachedRefraction = gameObject.AddComponent<BossPhase2_Refraction>();
        }

        BossArmStretch armStretch = GetComponent<BossArmStretch>();
        if (armStretch == null)
        {
            armStretch = gameObject.AddComponent<BossArmStretch>();
        }
        cachedArmStretch = armStretch;
        armStretch.FindBones(initialVisualRoot);

#if UNITY_EDITOR
        if (GetComponent<BossSandboxHUD>() == null)
        {
            gameObject.AddComponent<BossSandboxHUD>();
        }
#endif

        DesativarTodosOsTrails();

        // Aplica os valores calibrados oficiais do Grab na primeira vez (evita sobrescrita por dados antigos em cena aberta)
        if (grabCalibratedDefaultsVersion < 1)
        {
            grabArmStretchDelay = 0.75f;
            grabArmStretchMultiplier = 3.00f;
            grabHitboxDelay = 0.75f;
            grabRange = 14.0f;
            grabWidth = 2.6f;
            grabAnimSpeed = 1.15f;
            grabUseRightArm = true;
            grabCalibratedDefaultsVersion = 1;
        }
    }

    /// <summary>
    /// Vincula spineBone e as hitboxes de mão exclusivamente ao modelo visual ativo (Fase 2 ou Fase 3),
    /// evitando criar hitboxes fantasmas em ossos de braço (UpperArm/ForeArm) ou na malha desativada de outra fase.
    /// </summary>
    private void RebindVisualRigReferences(GameObject activeVisualRoot)
    {
        Transform searchRoot = activeVisualRoot != null ? activeVisualRoot.transform : transform;

        // 1. Spine bone do modelo ativo
        Transform foundSpine = null;
        foreach (Transform bone in searchRoot.GetComponentsInChildren<Transform>(true))
        {
            string n = bone.name.ToLower();
            if (n.Contains("spine") || n.Contains("chest") || n.Contains("coluna") || n.Contains("tronco") || n.Contains("torso"))
            {
                foundSpine = bone;
                break;
            }
        }
        if (foundSpine != null) spineBone = foundSpine;

        // 2. Desativa hitboxes antigas antes de trocar de modelo
        DesativarTodosOsTrails();
        allHandHitboxes.Clear();
        BossHandHitbox resolvedLeft = null;
        BossHandHitbox resolvedRight = null;

        // Prioriza BossHandHitbox já configurados no prefab dentro do modelo visual ativo
        BossHandHitbox[] existingHitboxes = searchRoot.GetComponentsInChildren<BossHandHitbox>(true);
        foreach (BossHandHitbox hb in existingHitboxes)
        {
            if (hb == null) continue;
            if (!allHandHitboxes.Contains(hb)) allHandHitboxes.Add(hb);

            string lower = hb.name.ToLower();
            if (resolvedLeft == null && (hb.handSide == HandSide.Left || lower.Contains("left") || lower.Contains("esquerda")))
                resolvedLeft = hb;
            else if (resolvedRight == null && (hb.handSide == HandSide.Right || lower.Contains("right") || lower.Contains("direita")))
                resolvedRight = hb;
        }

        // Fallback: só cria BossHandHitbox em ossos de MÃO reais (nunca em UpperArm/ForeArm) se o modelo ativo ainda não tiver nenhum
        if (allHandHitboxes.Count == 0)
        {
            foreach (Transform t in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();
                bool isRealHand = (n.Contains("hand") || n.Contains("mão") || n.Contains("fist") || n.Contains("wrist"))
                                  && !n.Contains("thumb") && !n.Contains("index") && !n.Contains("middle")
                                  && !n.Contains("ring") && !n.Contains("pinky") && !n.Contains("finger");
                if (!isRealHand) continue;

                BossHandHitbox hb = t.GetComponent<BossHandHitbox>() ?? t.gameObject.AddComponent<BossHandHitbox>();
                if (n.Contains("left") || n.Contains("esquerda")) hb.handSide = HandSide.Left;
                else if (n.Contains("right") || n.Contains("direita")) hb.handSide = HandSide.Right;

                Collider col = t.GetComponent<Collider>();
                if (col != null) hb.handCollider = col;

                allHandHitboxes.Add(hb);
                if (resolvedLeft == null && hb.handSide == HandSide.Left) resolvedLeft = hb;
                else if (resolvedRight == null && hb.handSide == HandSide.Right) resolvedRight = hb;
            }
        }

        if (resolvedLeft == null && allHandHitboxes.Count > 0) resolvedLeft = allHandHitboxes[0];
        if (resolvedRight == null && allHandHitboxes.Count > 1) resolvedRight = allHandHitboxes[1];

        leftHandHitbox = resolvedLeft;
        rightHandHitbox = resolvedRight;

        // Mantém BossArmStretch sempre sincronizado com o modelo visual ativo (Fase 2 e Fase 3!)
        BossArmStretch stretch = GetComponent<BossArmStretch>();
        if (stretch != null)
        {
            stretch.FindBones(activeVisualRoot);
        }

        // Cacheia os ossos dos pés do modelo visual ativo para ancoragem no chão em LateUpdate (evita pés subindo ao agachar!)
        leftFootBone = null;
        rightFootBone = null;
        hasCalibratedFootBaseline = false;
        currentFootGroundOffsetY = 0f;
        Animator activeModelAnim = searchRoot.GetComponentInChildren<Animator>(true);
        if (activeModelAnim != null && activeModelAnim.isHuman)
        {
            leftFootBone = activeModelAnim.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFootBone = activeModelAnim.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        if (leftFootBone == null || rightFootBone == null)
        {
            foreach (Transform b in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                string bn = b.name.ToLower();
                if (leftFootBone == null && bn.Contains("leftfoot") && !bn.Contains("toe")) leftFootBone = b;
                else if (rightFootBone == null && bn.Contains("rightfoot") && !bn.Contains("toe")) rightFootBone = b;
            }
        }
    }

    /// <summary>
    /// Interrompe de forma limpa qualquer ataque/combo/teleporte em andamento (usado em Stun, Troca de Fase e Morte).
    /// Garante que nenhuma flag ou agente fique travado fora do NavMesh.
    /// </summary>
    // O aviso existe fora da hierarquia do boss. StopCoroutine pode interromper o
    // ataque sem executar o finally, por isso o dono cancela o aviso explicitamente.
    private GameObject skyStunMarker;
    private GolemSkyStunVFX skyStunVfx;

    private void CancelSkyStunTelegraph()
    {
        if (skyStunMarker != null) Destroy(skyStunMarker);
        if (skyStunVfx != null) skyStunVfx.CancelAnticipation();
        skyStunMarker = null;
        skyStunVfx = null;
    }

    private void InterruptActiveCombatActions()
    {
        CancelSkyStunTelegraph();
        if (activeActionCoroutine != null)
        {
            StopCoroutine(activeActionCoroutine);
            activeActionCoroutine = null;
        }
        if (spellFreezeCoroutine != null)
        {
            StopCoroutine(spellFreezeCoroutine);
            spellFreezeCoroutine = null;
        }
        if (hitstopCoroutine != null)
        {
            StopCoroutine(hitstopCoroutine);
            hitstopCoroutine = null;
            hasSavedPreHitstopAnimSpeed = false;
        }
        orbitTime = closeRangeStayTimer = farRangeStayTimer = 0f;
        nextFastRecoveryTime = punishWindowEndTime = 0f;

        isAttacking = false;
        isRecovering = false;
        isCastingSpell = false;
        isExecutingCombo = false;
        isTeleporting = false;
        isSprinting = false;
        isAirborneJumpAttack = false;
        suppressFootGroundAnchor = false;
        hasLockedStompPose = false;

        // Reseta todos os estados de Fase 3 para impedir qualquer soft-lock (invisível/submerso/invulnerável/beam preso)!
        phase3IsChannelingBurrow = false;
        phase3BurrowWasInterrupted = false;
        phase3SuppressXRay = false;
        phase3IsTaunting = false;
        phase3TauntWasInterrupted = false;
        phase3ActiveBlockWindowEndTime = 0f;
        phase3IsDodging = false;

        if (phase3VisualsHiddenForBurrow)
        {
            SetPhase3VisualRenderersEnabled(true);
            phase3VisualsHiddenForBurrow = false;
        }
        if (visualPhase3 != null)
        {
            visualPhase3.transform.localPosition = Vector3.zero;
        }
        if (health != null && !IsDead && !isInvulnerableDuringTransition)
        {
            health.isInvulnerable = false;
        }
        if (activeEssenceBeamVfx != null)
        {
            activeEssenceBeamVfx.StopAndDissipate();
            activeEssenceBeamVfx = null;
        }
        if (activePhase3TempVfx != null)
        {
            Destroy(activePhase3TempVfx);
            activePhase3TempVfx = null;
        }
        if (cachedArmStretch != null)
        {
            cachedArmStretch.ResetAllBoneScales();
        }
        if (animator != null)
        {
            animator.speed = 1.0f;
        }

        ClearActiveMeleeTelegraph();
        ClearDebugHitboxVisual();
        ClearPoiseBreakAura();
        DesativarTodosOsTrails();

        if (agent != null && agent.enabled)
        {
            agent.updatePosition = true;
            agent.updateRotation = true;
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 8.0f, NavMesh.AllAreas))
            {
                agent.Warp(navHit.position);
            }
        }

        if (cachedRefraction == null) cachedRefraction = GetComponent<BossPhase2_Refraction>();
        if (cachedRefraction != null && IsInvisible && CurrentPhase == 2)
        {
            cachedRefraction.SetTemporaryVisibility(false);
        }
    }

    // =====================================================
    // ANIMATION EVENTS (Separados por Mão Esquerda / Mão Direita / Ambas)
    // =====================================================
    private bool ShouldAllowLegacyHandAnimEvent()
    {
        if (IsDead || IsStunned || !isAttacking || isRecovering) return false;
        if (useInspectorMeleeTiming && (CurrentPhase == 2 || CurrentPhase == 3)) return false;
        return true;
    }

    public void AnimEvent_EnableRightHand()
    {
        if (!ShouldAllowLegacyHandAnimEvent()) return;
        if (rightHandHitbox != null) rightHandHitbox.OnAnimationEvent_EnableHitbox();
    }

    public void AnimEvent_DisableRightHand()
    {
        if (rightHandHitbox != null) rightHandHitbox.OnAnimationEvent_DisableHitbox();
    }

    public void AnimEvent_EnableLeftHand()
    {
        if (!ShouldAllowLegacyHandAnimEvent()) return;
        if (leftHandHitbox != null) leftHandHitbox.OnAnimationEvent_EnableHitbox();
    }

    public void AnimEvent_DisableLeftHand()
    {
        if (leftHandHitbox != null) leftHandHitbox.OnAnimationEvent_DisableHitbox();
    }

    public void AnimEvent_EnableBothHands()
    {
        if (!ShouldAllowLegacyHandAnimEvent()) return;
        if (leftHandHitbox != null) leftHandHitbox.OnAnimationEvent_EnableHitbox();
        if (rightHandHitbox != null) rightHandHitbox.OnAnimationEvent_EnableHitbox();
    }

    public void AnimEvent_DisableBothHands()
    {
        DesativarTodosOsTrails();
    }

    public void AnimEvent_GroundImpact()
    {
        if (!ShouldAllowLegacyHandAnimEvent()) return;
        if (leftHandHitbox != null) leftHandHitbox.OnAnimationEvent_GroundImpact();
        if (rightHandHitbox != null) rightHandHitbox.OnAnimationEvent_GroundImpact();
    }

    /// <summary>
    /// Executa o feitiço ou impacto mágico disparado pelo Animation Event do clipe de magia.
    /// </summary>
    public virtual void CastSpell()
    {
        if (bossAudio != null) { bossAudio.PlaySpellCast(); bossAudio.PlayCrystalSpikes(); }
        AnimEvent_GroundImpact();
        TriggerCameraShake(0.3f, 0.18f);
        if (showDebugLog) Debug.Log("[BossController] 🪄 CastSpell executado via Animation Event!");
    }

    private GameObject activeMeleeTelegraph;
    private bool hasLockedStompPose = false;
    private Vector3 lockedStompOrigin;
    private Vector3 lockedStompForward = Vector3.forward;
    private Vector3 lastLocomotionCheckPos;
    private bool hasLocomotionCheckPos = false;

    private void ClearActiveMeleeTelegraph()
    {
        if (activeMeleeTelegraph != null)
        {
            Destroy(activeMeleeTelegraph);
            activeMeleeTelegraph = null;
        }
    }

    private static void DisableCollidersInHierarchy(GameObject root)
    {
        if (root == null) return;
        Collider[] cols = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) cols[i].enabled = false;
        }
    }

    private GameObject CreateGroundCircleTelegraph(Vector3 groundPos, float radius, Color color)
    {
        ClearActiveMeleeTelegraph();
        if (!showGroundTelegraphs) return null;
        GameObject ring = new GameObject("Boss_GroundCircleTelegraph");
        ring.transform.position = new Vector3(groundPos.x, groundPos.y + 0.08f, groundPos.z);

        LineRenderer lr = ring.AddComponent<LineRenderer>();
        const int segs = 36;
        lr.positionCount = segs;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.startWidth = 0.22f;
        lr.endWidth = 0.22f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material sharedLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedLineMat != null) lr.sharedMaterial = sharedLineMat;
        lr.startColor = color;
        lr.endColor = color;

        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }

        // Anel interno de preenchimento sutil
        GameObject inner = new GameObject("InnerRing");
        inner.transform.SetParent(ring.transform, false);
        LineRenderer innerLr = inner.AddComponent<LineRenderer>();
        innerLr.positionCount = segs;
        innerLr.loop = true;
        innerLr.useWorldSpace = false;
        innerLr.startWidth = 0.10f;
        innerLr.endWidth = 0.10f;
        innerLr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        innerLr.receiveShadows = false;
        if (sharedLineMat != null) innerLr.sharedMaterial = sharedLineMat;
        Color innerCol = new Color(color.r, color.g, color.b, color.a * 0.45f);
        innerLr.startColor = innerCol;
        innerLr.endColor = innerCol;
        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            innerLr.SetPosition(i, new Vector3(Mathf.Cos(a) * (radius * 0.55f), 0f, Mathf.Sin(a) * (radius * 0.55f)));
        }

        activeMeleeTelegraph = ring;
        return ring;
    }

    private GameObject CreateGroundConeTelegraph(Vector3 groundOrigin, Vector3 forwardDir, float radius, float totalConeAngleDeg, Color color)
    {
        ClearActiveMeleeTelegraph();
        if (!showGroundTelegraphs) return null;
        forwardDir.y = 0f;
        if (forwardDir.sqrMagnitude < 0.001f) forwardDir = Vector3.forward;
        forwardDir.Normalize();

        GameObject cone = new GameObject("Boss_GroundConeTelegraph");
        cone.transform.position = new Vector3(groundOrigin.x, groundOrigin.y + 0.08f, groundOrigin.z);
        cone.transform.rotation = Quaternion.LookRotation(forwardDir, Vector3.up);

        LineRenderer lr = cone.AddComponent<LineRenderer>();
        const int arcSteps = 18;
        lr.positionCount = arcSteps + 3; // origem -> arco esquerdo até direito -> origem
        lr.loop = false;
        lr.useWorldSpace = false;
        lr.startWidth = 0.20f;
        lr.endWidth = 0.20f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material sharedConeMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedConeMat != null) lr.sharedMaterial = sharedConeMat;
        lr.startColor = color;
        lr.endColor = color;

        float halfAngle = totalConeAngleDeg * 0.5f;
        lr.SetPosition(0, Vector3.zero);
        for (int i = 0; i <= arcSteps; i++)
        {
            float t = i / (float)arcSteps;
            float angDeg = Mathf.Lerp(-halfAngle, halfAngle, t);
            float rad = angDeg * Mathf.Deg2Rad;
            lr.SetPosition(i + 1, new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius));
        }
        lr.SetPosition(arcSteps + 2, Vector3.zero);

        activeMeleeTelegraph = cone;
        return cone;
    }

    public void AnimEvent_StompImpact()
    {
        // Previne disparo duplo consecutivo (ex: AnimationEvent no FBX + chamada de segurança no script)
        if (Time.time - lastStompImpactTime < 0.35f)
        {
            return;
        }
        lastStompImpactTime = Time.time;
        ClearActiveMeleeTelegraph();

        if (stompSound != null) PlayStompSound();
        else if (bossAudio != null) bossAudio.PlayStompImpact();

        Vector3 groundPos = hasLockedStompPose
            ? lockedStompOrigin
            : ResolveGroundPosition(transform.position, transform.position.y);
        Vector3 stompFwd = hasLockedStompPose
            ? lockedStompForward
            : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (stompFwd.sqrMagnitude < 0.001f) stompFwd = Vector3.forward;

        // 1. Busca AUTOMATICAMENTE o objeto de VFX que é exclusivamente o Stomp (Pisada frontal no pé)
        if (stompVFXChildObject == null || stompVFXChildObject == jumpAttackVFXChildObject || stompVFXChildObject.name.ToLower().Contains("centro") || stompVFXChildObject.name.ToLower().Contains("radial"))
        {
            Transform found = transform.Find("Stomp") ?? transform.Find("VFX_Stomp") ?? transform.Find("Pisada") ?? transform.Find("StompVFX");
            if (found == null)
            {
                foreach (Transform child in GetComponentsInChildren<Transform>(true))
                {
                    string n = child.name.ToLower();
                    if ((n.Contains("stomp") || n.Contains("pisada")) && !n.Contains("centro") && !n.Contains("jump") && !n.Contains("radial"))
                    {
                        found = child;
                        break;
                    }
                }
            }
            if (found != null) stompVFXChildObject = found.gameObject;
        }

        // 2. Dispara o VFX desacoplado estritamente no CHÃO REAL (sem colisores físicos!)
        if (stompVFXChildObject != null)
        {
            Vector3 spawnPos = new Vector3(groundPos.x, groundPos.y + 0.04f, groundPos.z);
            Quaternion spawnRot = stompVFXChildObject.transform.rotation;
            Vector3 spawnScale = stompVFXChildObject.transform.lossyScale;

            GameObject worldStomp = Instantiate(stompVFXChildObject, spawnPos, spawnRot, null);
            worldStomp.transform.localScale = spawnScale;
            DisableCollidersInHierarchy(worldStomp);
            worldStomp.SetActive(true);

            // Mantém o objeto filho de referência oculto no Boss
            stompVFXChildObject.SetActive(false);

            ParticleSystem[] psList = worldStomp.GetComponentsInChildren<ParticleSystem>(true);
            if (psList != null && psList.Length > 0)
            {
                foreach (var ps in psList)
                {
                    ps.gameObject.SetActive(true);
                    var main = ps.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    ps.Clear(true);
                    ps.time = 0f;
                    ps.Play(true);
                }
            }

            // Dano progressivo em cone amplo e imponente (11.5m / 84°)
            BossStompConeHitbox coneHitbox = worldStomp.GetComponent<BossStompConeHitbox>();
            if (coneHitbox == null) coneHitbox = worldStomp.GetComponentInChildren<BossStompConeHitbox>();
            if (coneHitbox == null) coneHitbox = worldStomp.AddComponent<BossStompConeHitbox>();
            coneHitbox.StartWave(gameObject, groundPos, stompFwd, 11.5f, 84f);
            ShowDebugHitboxWindow(groundPos, stompFwd, 11.5f, 84f, 0.28f);

            Destroy(worldStomp, 4.0f);

            Debug.Log($"🦶 [BOSS STOMP] ✅ Disparou VFX Desacoplado no Chão Real: '{worldStomp.name}'!");
        }
        else
        {
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(groundPos + Vector3.up * 0.05f, 6.0f, new Color(0f, 0.95f, 1f, 0.95f), new Color(0.8f, 0.1f, 1f, 0f), 0.35f, 1.0f);
            AplicarDanoEKnockbackEmArea(groundPos, 5.5f, 35, 14.0f, 0.25f);
        }

        // Camera Shake, Ancoragem, VFX e Impact Frame da Vefects
        TriggerCameraShake(0.38f, 0.25f);
        VFXManager.Play(VFXType.BossStompShockwave, groundPos + stompFwd * 1.5f + Vector3.up * 0.05f, Quaternion.LookRotation(stompFwd, Vector3.up));
        VFXManager.Play(VFXType.ImpactFrame, groundPos + stompFwd * 1.5f + Vector3.up * 0.4f, Quaternion.identity);
        SnapToGround();
    }

    public void AnimEvent_JumpImpact()
    {
        // Previne disparo duplo consecutivo (ex: AnimationEvent no FBX + chamada de segurança no script)
        if (Time.time - lastJumpImpactTime < 0.35f)
        {
            return;
        }
        lastJumpImpactTime = Time.time;
        ClearActiveMeleeTelegraph();

        if (jumpSound != null) PlayJumpSound();
        else if (bossAudio != null) bossAudio.PlayJumpImpact();

        // Garante que o Boss esteja 100% pousado no CHÃO REAL no momento exato do impacto (nunca flutuando sobre VFX!)
        Vector3 groundPos = ResolveGroundPosition(transform.position, transform.position.y);
        transform.position = groundPos;
        if (agent != null && agent.enabled)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(groundPos, out UnityEngine.AI.NavMeshHit navHit, 4.0f, UnityEngine.AI.NavMesh.AllAreas))
            {
                agent.Warp(navHit.position);
                groundPos = navHit.position;
                transform.position = groundPos;
            }
            agent.updatePosition = true;
        }

        // 1. Busca AUTOMATICAMENTE o objeto de VFX de salto (Prioriza Stomp_Radial_360)
        if (jumpAttackVFXChildObject == null)
        {
            Transform found = transform.Find("Stomp_Radial_360") ?? transform.Find("JumpAttack") ?? transform.Find("VFX_JumpAttack") ?? transform.Find("Salto") ?? transform.Find("Jump") ?? transform.Find("centro");
            if (found == null)
            {
                foreach (Transform child in GetComponentsInChildren<Transform>(true))
                {
                    string n = child.name.ToLower();
                    if (n.Contains("radial") || n.Contains("jump") || n.Contains("salto") || n.Contains("centro"))
                    {
                        found = child;
                        break;
                    }
                }
            }
            if (found != null) jumpAttackVFXChildObject = found.gameObject;
        }

        // 2. Dispara o VFX de salto DESACOPLADO estritamente no CHÃO REAL e SEM colisores físicos!
        float effectiveJumpRadius = Mathf.Clamp(jumpAttackRadius, 5.0f, 18.0f);
        float jumpVisualScaleFactor = effectiveJumpRadius / 7.5f;

        if (jumpAttackVFXChildObject != null)
        {
            Vector3 spawnPos = new Vector3(groundPos.x, groundPos.y + 0.04f, groundPos.z);
            Quaternion spawnRot = jumpAttackVFXChildObject.transform.rotation;
            Vector3 spawnScale = jumpAttackVFXChildObject.transform.lossyScale;

            GameObject worldJump = Instantiate(jumpAttackVFXChildObject, spawnPos, spawnRot, null);
            worldJump.transform.localScale = spawnScale * jumpVisualScaleFactor;
            DisableCollidersInHierarchy(worldJump);
            worldJump.SetActive(true);

            jumpAttackVFXChildObject.SetActive(false);

            ParticleSystem[] psList = worldJump.GetComponentsInChildren<ParticleSystem>(true);
            if (psList != null && psList.Length > 0)
            {
                foreach (var ps in psList)
                {
                    ps.gameObject.SetActive(true);
                    var main = ps.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    ps.Clear(true);
                    ps.time = 0f;
                    ps.Play(true);
                }
            }

            Destroy(worldJump, 4.0f);
            Debug.Log($"💥 [BOSS JUMP ATTACK] ✅ Disparou VFX Desacoplado no Chão Real: '{worldJump.name}' (escala {jumpVisualScaleFactor:F2}x para raio {effectiveJumpRadius:F1}m)!");
        }
        else
        {
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(groundPos + Vector3.up * 0.05f, effectiveJumpRadius, new Color(1f, 0.25f, 0.85f, 1.0f), new Color(0f, 0.9f, 1f, 0f), 0.45f, 1.5f);
        }

        // Onda visual extra no chão garantindo leitura 1:1 da borda real do raio aumentado
        VFX_BossShockwave.CriarEfeitoOndaDeChoque(groundPos + Vector3.up * 0.07f, effectiveJumpRadius, new Color(1f, 0.22f, 0.58f, 0.92f), new Color(0.15f, 0.92f, 1f, 0f), 0.42f, 0.85f);

        // Hitbox AoE EXPANSIVA confiável alinhada 1:1 com jumpAttackRadius (11.5m padrão)!
        StartCoroutine(ExpandingJumpShockwaveDamageRoutine(groundPos, effectiveJumpRadius, 45, 18.0f, 0.42f));
        ShowDebugHitboxWindow(groundPos, transform.forward, effectiveJumpRadius, 360f, 0.42f);
        TriggerCameraShake(0.55f, 0.40f);
        VFXManager.Play(VFXType.BossJumpShockwave, groundPos + Vector3.up * 0.05f, Quaternion.identity);
        VFXManager.Play(VFXType.ImpactFrame, groundPos + Vector3.up * 0.5f, Quaternion.identity);
        Debug.Log($"💥 [BOSS JUMP ATTACK] Pouso ancorado no solo + onda expansiva {effectiveJumpRadius:F1}m!");

        SnapToGround();
    }

    private IEnumerator ExpandingJumpShockwaveDamageRoutine(Vector3 center, float maxRadius, int damage, float pushForce, float expandDuration)
    {
        bool hasHitPlayer = false;
        float elapsed = 0f;
        float startRadius = Mathf.Min(4.2f, maxRadius * 0.45f);

        while (elapsed < expandDuration && !hasHitPlayer && !IsDead)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, expandDuration));
            float currentRadius = Mathf.Lerp(startRadius, maxRadius, t);

            if (playerTransform == null) playerTransform = FindPlayerTransform();
            if (playerTransform != null)
            {
                float planarDist = Vector3.Distance(
                    new Vector3(playerTransform.position.x, 0f, playerTransform.position.z),
                    new Vector3(center.x, 0f, center.z));
                float heightDiff = Mathf.Abs(playerTransform.position.y - center.y);

                if (planarDist <= currentRadius + 0.35f && heightDiff <= 3.2f)
                {
                    PlayerHealth ph = playerTransform.GetComponent<PlayerHealth>();
                    if (ph == null) ph = playerTransform.GetComponentInParent<PlayerHealth>();
                    if (ph != null)
                    {
                        hasHitPlayer = true;
                        bool wasInvuln = ph.isInvulnerable;
                        ph.TakeDamage(damage, gameObject);

                        if (!wasInvuln)
                        {
                            Vector3 pushDir = Vector3.ProjectOnPlane(playerTransform.position - center, Vector3.up);
                            if (pushDir.sqrMagnitude < 0.001f) pushDir = transform.forward;
                            pushDir.Normalize();

                            PlayerM pm = ph.GetComponent<PlayerM>();
                            if (pm == null) pm = ph.GetComponentInParent<PlayerM>();
                            if (pm != null)
                            {
                                pm.ApplyExternalKnockback(pushDir * Mathf.Max(24f, pushForce * 1.35f), 0.34f);
                            }

                            VFXManager.Play(VFXType.ImpactFrame, playerTransform.position + Vector3.up * 1.0f, Quaternion.identity);
                            VFXManager.Play(VFXType.ImpactEyeCandy, playerTransform.position + Vector3.up * 1.0f, Quaternion.identity);
                            TriggerHeavyPlayerHitFeedback(0.52f, 0.44f, 0.075f);
                        }
                    }
                }
            }

            yield return null;
        }
    }

    /// <summary>
    /// Ancoragem no solo no pouso do salto / pisada (corrige tanto afundamento quanto flutuação acima do piso).
    /// </summary>
    public void SnapToGround()
    {
        StartCoroutine(SnapToGroundRoutine());
    }

    private IEnumerator SnapToGroundRoutine()
    {
        float timer = 0f;
        while (timer < 0.65f)
        {
            timer += Time.deltaTime;
            Vector3 floorPos = ResolveGroundPosition(transform.position, transform.position.y);
            if (Mathf.Abs(transform.position.y - floorPos.y) > 0.02f)
            {
                transform.position = new Vector3(transform.position.x, floorPos.y, transform.position.z);
            }
            yield return null;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(transform.position, out UnityEngine.AI.NavMeshHit navHit, 2.5f, UnityEngine.AI.NavMesh.AllAreas))
            {
                agent.Warp(navHit.position);
            }
        }
    }

    private void AplicarDanoEKnockbackEmArea(Vector3 centro, float raio, int dano, float forcaEmpurrao, float proporcaoVertical = 1.0f)
    {
        int hitCount = Physics.OverlapSphereNonAlloc(centro + Vector3.up * 0.8f, raio + 0.35f, sharedAreaOverlapBuf);
        PlayerHealth hitPlayer = null;
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = sharedAreaOverlapBuf[i];
            if (col == null) continue;
            if (!col.CompareTag("Player")) continue;

            PlayerHealth ph = col.GetComponent<PlayerHealth>();
            if (ph == null) ph = col.GetComponentInParent<PlayerHealth>();
            if (ph == null || ph == hitPlayer) continue;

            // Garante distância planar limpa + checagem vertical justa alinhada 1:1 com o anel visual
            float planarDist = Vector3.Distance(
                new Vector3(ph.transform.position.x, 0f, ph.transform.position.z),
                new Vector3(centro.x, 0f, centro.z));
            float heightDiff = Mathf.Abs(ph.transform.position.y - centro.y);
            if (planarDist > raio + 0.18f || heightDiff > 2.9f) continue;

            hitPlayer = ph;
            bool wasInvuln = ph.isInvulnerable;
            ph.TakeDamage(dano, gameObject);
            if (wasInvuln) break;

            Vector3 pushDir = Vector3.ProjectOnPlane(ph.transform.position - centro, Vector3.up);
            if (pushDir.sqrMagnitude < 0.001f) pushDir = transform.forward;
            pushDir.Normalize();

            PlayerM pm = ph.GetComponent<PlayerM>();
            if (pm == null) pm = ph.GetComponentInParent<PlayerM>();
            if (pm != null)
            {
                pm.ApplyExternalKnockback(pushDir * Mathf.Max(22f, forcaEmpurrao * 1.35f), 0.32f);
            }
            else
            {
                Rigidbody rbPlayer = ph.GetComponent<Rigidbody>();
                if (rbPlayer == null) rbPlayer = ph.GetComponentInParent<Rigidbody>();
                if (rbPlayer != null && !rbPlayer.isKinematic)
                {
                    Vector3 dirFinal = (pushDir + Vector3.up * proporcaoVertical).normalized;
                    Vector3 vel = rbPlayer.linearVelocity;
                    vel.y = 0f;
                    rbPlayer.linearVelocity = vel;
                    rbPlayer.AddForce(dirFinal * Mathf.Max(20f, forcaEmpurrao * 1.3f), ForceMode.Impulse);
                }
            }
            VFXManager.Play(VFXType.ImpactEyeCandy, ph.transform.position + Vector3.up * 1.0f, Quaternion.identity);
            TriggerHeavyPlayerHitFeedback(0.38f, 0.30f, 0.045f);
            break;
        }
    }

    void LateUpdate()
    {
        // Ancoragem inteligente dos pés no chão — pausada durante o Burrow (afundamento -3.6m e salto parabólico +3.9m)!
        if (!suppressFootGroundAnchor && animator != null && animator.transform != transform && !IsDead)
        {
            Vector3 lp = animator.transform.localPosition;
            lp.x = 0f;
            lp.z = 0f;

            if (isAirborneJumpAttack || leftFootBone == null || rightFootBone == null)
            {
                currentFootGroundOffsetY = Mathf.Lerp(currentFootGroundOffsetY, 0f, Time.deltaTime * 16f);
                lp.y = currentFootGroundOffsetY;
                animator.transform.localPosition = lp;
            }
            else
            {
                // Mede o pé mais baixo SEM o nosso offset anterior para evitar feedback infinito
                float rawMinFootY = Mathf.Min(leftFootBone.position.y, rightFootBone.position.y) - currentFootGroundOffsetY;

                if (!hasCalibratedFootBaseline && !isAttacking && !isCastingSpell && !isRecovering && !isTeleporting && !isInRefractionSequence)
                {
                    footBaselineOffsetY = Mathf.Clamp(rawMinFootY - transform.position.y, 0.04f, 0.35f);
                    hasCalibratedFootBaseline = true;
                }

                float desiredFootY = transform.position.y + footBaselineOffsetY;
                float targetOffsetY = Mathf.Clamp(desiredFootY - rawMinFootY, -1.25f, 0.25f);
                currentFootGroundOffsetY = Mathf.Lerp(currentFootGroundOffsetY, targetOffsetY, Time.deltaTime * 22f);

                lp.y = currentFootGroundOffsetY;
                animator.transform.localPosition = lp;
            }
        }

        // Inclinação suave da coluna (Spine Tilt): durante Stagger/Poise Break o Boss se curva visivelmente vulnerável!
        if (spineBone != null)
        {
            bool isPostureBroken = (CurrentState == BossState.Stunned && isVulnerableCoreExposed);
            bool isMeleeActive = isAttacking ||
                (leftHandHitbox != null && leftHandHitbox.enabled) ||
                (rightHandHitbox != null && rightHandHitbox.enabled);

            float targetTilt = isPostureBroken ? 28f : (isMeleeActive ? attackTiltAngle : 0f);
            currentTilt = Mathf.Lerp(currentTilt, targetTilt, Time.deltaTime * tiltSmoothSpeed);

            if (currentTilt > 0.1f)
            {
                spineBone.Rotate(Vector3.right * currentTilt, Space.Self);
            }
        }
    }

    void Start()
    {
        bossInitialArenaPos = transform.position;

        // Aplica config do ScriptableObject (com escalonamento de Endless sem alterar o asset)
        float endlessHpMult = (RunManager.instance != null && RunManager.instance.isEndlessMode)
            ? RunManager.instance.GetEndlessHpMultiplier()
            : 1f;
        endlessSpeedMultiplier = (RunManager.instance != null && RunManager.instance.isEndlessMode)
            ? RunManager.instance.GetEndlessEnemyMoveSpeedMultiplier()
            : 1f;

        if (phaseConfig != null)
        {
            health.maxHealth = Mathf.RoundToInt(phaseConfig.maxHealth * endlessHpMult);
            health.ResetHealth();

            if (agent != null)
            {
                agent.speed = phaseConfig.baseSpeed * endlessSpeedMultiplier;
                agent.angularSpeed = phaseConfig.rotationSpeed;
                agent.isStopped = true; // Parado até a luta começar (mantém aderência ao NavMesh)
            }
        }
        else
        {
            Debug.LogWarning("[BossController] ⚠️ BossPhaseConfig não atribuído! Usando defaults do DummyHealth.");
        }

        // Garante que a barra de Poise seja proporcional à vida do Boss (evita Stagger a cada combo)
        float minSensiblePoise = Mathf.Max(450f, health.maxHealth * 0.24f);
        if (maxPoise < minSensiblePoise)
        {
            maxPoise = Mathf.Round(minSensiblePoise);
        }
        currentPoise = maxPoise;

        lastCheckedHP = health.maxHealth;

        // Configura o override de morte do DummyHealth para redirecionar para nossa lógica
        health.onDeathOverride = OnBossDeath;
        health.onDamageTaken += OnDamageTaken;

        // Encontra o player com múltiplos fallbacks
        playerTransform = FindPlayerTransform();

        // Garante que o Canvas da barra de vida exista na cena do Boss
        EnsureHealthBarUI();

        // Instancia o sistema de partículas de gotejamento como FILHO do Boss
        // para que caminhe junto com ele durante a refração (invisibilidade)
        if (drippingParticlePrefab != null && drippingInstance == null)
        {
            Vector3 offset = Vector3.up * 1.2f;
            GameObject drippingObj = Instantiate(drippingParticlePrefab, transform.position + offset, Quaternion.identity, transform);
            drippingObj.transform.localPosition = offset;
            drippingInstance = drippingObj.GetComponent<ParticleSystem>();
            if (drippingInstance != null)
            {
                drippingInstance.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        // Começa em Idle — espera o BossCombatTrigger ou auto-start em cenas de teste
        CurrentState = BossState.Idle;

        //StartFight();
    }

    private Transform FindPlayerTransform()
    {
        if (playerTransform != null && playerTransform.gameObject.activeInHierarchy)
            return playerTransform;

        // 1. Tenta por Tag "Player"
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) return p.transform;

        // 2. Tenta por Componente PlayerHealth
        PlayerHealth ph = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
        if (ph != null) return ph.transform;

        // 3. Tenta por Componente PlayerM
        PlayerM pm = UnityEngine.Object.FindFirstObjectByType<PlayerM>();
        if (pm != null) return pm.transform;

        // 4. Tenta qualquer GameObject cujo nome contenha "player", "astro", "astronaut"
        GameObject[] all = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (GameObject obj in all)
        {
            string n = obj.name.ToLower();
            if (n.Contains("player") || n.Contains("astro") || n.Contains("astronaut"))
                return obj.transform;
        }

        return null;
    }

    void Update()
    {
        if (!isSandboxLocomotionTest)
        {
            UpdateAnimationState();
        }

        if (playerTransform == null)
            playerTransform = FindPlayerTransform();

#if UNITY_EDITOR
        // Atalhos rápidos de playtest no Editor: F6 pula direto para Fase 2 | F7 pula direto para Fase 3 (funciona até no Sandbox!)
        if (Input.GetKeyDown(KeyCode.F6))
        {
            RunStatsManager.Instance?.MarkRunModified("atalho F6 (pular Boss p/ Fase 2)");
            DebugSkipToPhase(2);
            return;
        }
        if (Input.GetKeyDown(KeyCode.F7))
        {
            RunStatsManager.Instance?.MarkRunModified("atalho F7 (pular Boss p/ Fase 3)");
            DebugSkipToPhase(3);
            return;
        }
#endif

        // Se o boss estiver em modo Sandbox / congelado pelo tester, não roda IA automática
        if (OverrideMovement)
        {
            if (!isSandboxLocomotionTest && agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
            return;
        }

        // Se o boss estiver em Idle, auto-inicia o combate se o player estiver dentro da distância de detecção ou se o boss tomar dano
        if (CurrentState == BossState.Idle)
        {
            if (playerTransform != null)
            {
                float distToPlayer = Vector3.Distance(transform.position, playerTransform.position);
                if (distToPlayer <= detectionDistance || (health != null && health.CurrentHealth < health.maxHealth))
                {
                    StartFight();
                }
            }
        }

        if (CurrentState == BossState.Idle || CurrentState == BossState.Dead) return;

        // Monitora HP para transições de fase e eventos
        CheckHealthTransitions();
        UpdatePhase3CoreAura();

        // Timers só descontam quando o Boss está LIVRE (garantindo abertura real após cada golpe/magia!)
        if (CanInitiateAction)
        {
            if (meleeTimer > 0) meleeTimer -= Time.deltaTime;
            if (acidSpitTimer > 0) acidSpitTimer -= Time.deltaTime;
            if (phase3ThornTimer > 0) phase3ThornTimer -= Time.deltaTime;
        }

        // Regeneração real da barra de Poise quando o jogador fica sem golpear por poiseRegenDelay segundos
        if (CurrentState != BossState.Stunned && currentPoise < maxPoise && (Time.time - timeSinceLastDamage) >= poiseRegenDelay)
        {
            currentPoise = Mathf.Min(maxPoise, currentPoise + poiseRegenRate * Time.deltaTime);
        }

        // Lógica por estado
        switch (CurrentState)
        {
            case BossState.Phase1:
            case BossState.Phase2:
            case BossState.Phase3:
                HandleCombatUpdate();
                break;

            case BossState.Stunned:
                // Não faz nada — o stun coroutine controla a saída
                break;
        }

        // Sangue ácido durante invisibilidade
        HandleToxicBloodDrip();
    }

    private void UpdateAnimationState()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (animator == null) return;

        if (CurrentState == BossState.Dead || CurrentState == BossState.Stunned)
        {
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            return;
        }

        // Se estiver executando qualquer ataque melee, recovery, magia (Spell), teleporte ou Caçada dos Espelhos, desativa locomoção!
        if (isAttacking || isCastingSpell || isRecovering || isTeleporting || isInRefractionSequence || (cachedMestreDoSolo != null && cachedMestreDoSolo.Atacando))
        {
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            lastLocomotionCheckPos = transform.position;
            hasLocomotionCheckPos = true;
            return;
        }

        bool isMoving = false;
        float currentMoveSpeed = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            currentMoveSpeed = agent.velocity.magnitude;
            isMoving = currentMoveSpeed > 0.15f;
        }

        // Fallback caso o Boss esteja se movendo sem NavMesh ou acelerando
        if (hasLocomotionCheckPos && Time.deltaTime > 0.0001f)
        {
            Vector3 flatDelta = Vector3.ProjectOnPlane(transform.position - lastLocomotionCheckPos, Vector3.up);
            float realPlanarSpeed = flatDelta.magnitude / Time.deltaTime;
            if (realPlanarSpeed > currentMoveSpeed) currentMoveSpeed = realPlanarSpeed;
            if (realPlanarSpeed > 0.25f) isMoving = true;
        }
        lastLocomotionCheckPos = transform.position;
        hasLocomotionCheckPos = true;

        if (isMoving)
        {
            footstepTimer += Time.deltaTime;
            float stepInterval = isSprinting ? 0.35f : 0.55f;
            if (footstepTimer >= stepInterval)
            {
                footstepTimer = 0f;
                PlayFootstepSound();
            }
        }
        else
        {
            footstepTimer = 0.45f;
        }

        // Sprint removido a pedido: o Boss sempre caminha (Walk) com peso e encurta distância via Teleporte SharpBlur / Salto / Rajada!
        animator.SetBool("IsWalking", isMoving);
        animator.SetBool("isSprinting", false);
        animator.SetFloat("Speed", isMoving ? currentMoveSpeed : 0f);

        // Sincroniza a velocidade das pernas com o deslocamento real no chão (Walk no lugar e Walk real na mesma cadência 5.4 m/s!)
        if (!isAttacking && !isCastingSpell && !isRecovering && !isTeleporting && !isInRefractionSequence && hitstopCoroutine == null && animator != null)
        {
            if (CurrentPhase == 3)
            {
                animator.speed = isMoving ? Mathf.Clamp(currentMoveSpeed / 5.4f, 0.92f, 1.22f) : 1.0f;
            }
            else if (isMoving)
            {
                animator.speed = Mathf.Clamp(currentMoveSpeed / 5.4f, 0.96f, 1.12f);
            }
            else
            {
                animator.speed = 1.0f;
            }
        }
    }

    private Vector3 lastDripPosition;

    private void HandleToxicBloodDrip()
    {
        // Fase 2 agora é pura luz/cristal (Caçada dos Espelhos) — nunca pinga sangue ácido da Fase 3!
        if (!IsInvisible || CurrentPhase == 2) return;

#if UNITY_EDITOR
        if (toxicBloodPrefab == null)
        {
            toxicBloodPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/ToxicBlood.prefab");
        }
#endif

        if (toxicBloodPrefab == null)
        {
            toxicBloodPrefab = Resources.Load<GameObject>("ToxicBlood")
                            ?? Resources.Load<GameObject>("Enemies/Boss/ToxicBlood");
        }

        if (toxicBloodPrefab == null) return;

        // Ponto de origem do sangue
        Vector3 origin = footSpawnPoint != null ? footSpawnPoint.position : transform.position + Vector3.up * 0.5f;
        Vector3 spawnPos = origin;

        if (Physics.Raycast(origin + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 5.0f))
        {
            spawnPos = hit.point + Vector3.up * 0.02f;
        }
        else
        {
            spawnPos.y = transform.position.y + 0.02f;
        }

        toxicBloodTimer -= Time.deltaTime;
        float distFromLast = Vector3.Distance(spawnPos, lastDripPosition);

        // Só dropa se o timer expirar E o Boss tiver se movido pelo menos 2.2 metros longe da poça anterior!
        if (toxicBloodTimer <= 0f && (lastDripPosition == Vector3.zero || distFromLast >= 2.2f))
        {
            toxicBloodTimer = Mathf.Max(0.4f, toxicBloodInterval * 3f);
            lastDripPosition = spawnPos;

            Quaternion rot = toxicBloodPrefab.transform.rotation;
            GameObject bloodDrop = Instantiate(toxicBloodPrefab, spawnPos, rot);
            bloodDrop.transform.localScale = toxicBloodPrefab.transform.localScale;

            if (showDebugLog)
                Debug.Log($"[BossController] 🩸 Sangue ácido (Matheus) pingou com espaçamento de {distFromLast:F1}m em {spawnPos}");
        }
    }

    // TriggerDamageDripping removido — o gotejamento agora é contínuo via SetRefraction().

    // Fallback removido — sem o prefab ToxicBlood conectado, simplesmente não spawna nada.

    void OnDestroy()
    {
        if (CurrentState != BossState.Dead)
        {
            RestoreTimeScaleIfNotPaused();
        }
        if (health != null)
        {
            health.onDamageTaken -= OnDamageTaken;
        }
        // Limpa todos os eventos para evitar referências fantasmas
        BossEvents.ClearAll();
    }

    private void OnDamageTaken(int damage, GameObject attacker)
    {
        if (IsDead) return;
        PlayHitSound();

        if (CurrentPhase == 3 && damage > 0)
        {
            if (phase3IsChannelingBurrow && !phase3BurrowWasInterrupted)
            {
                phase3BurrowDamageTaken += damage;
                if (phase3BurrowDamageTaken >= 110)
                {
                    phase3BurrowWasInterrupted = true;
                }
            }
            if (phase3IsTaunting && !phase3TauntWasInterrupted)
            {
                phase3TauntDamageTaken += damage;
                if (phase3TauntDamageTaken >= 65)
                {
                    phase3TauntWasInterrupted = true;
                }
            }
        }
    }

    // =====================================================
    // 🛡️ FASE 3 — REAÇÃO DEFENSIVA: BLOCKING 1 & 2 (COM RISCO DE ERRAR TIMING!) + DODGE VS RANGED
    // =====================================================

    private bool IsPlayerUsingRangedWeapon()
    {
        if (playerTransform == null) playerTransform = FindPlayerTransform();
        if (playerTransform == null) return false;

        if (cachedPlayerWeaponManager == null)
        {
            cachedPlayerWeaponManager = playerTransform.GetComponent<Player_WeaponManager>()
                ?? playerTransform.GetComponentInChildren<Player_WeaponManager>(true);
        }
        if (cachedPlayerWeaponManager != null && cachedPlayerWeaponManager.currentWeapon != null)
        {
            if (cachedPlayerWeaponManager.currentWeapon.GetComponentInChildren<GunAttack>(true) != null) return true;
            if (cachedPlayerWeaponManager.currentWeapon.GetComponentInChildren<BoomerangWeapon>(true) != null) return true;
            string n = cachedPlayerWeaponManager.currentWeapon.name.ToLower();
            if (n.Contains("pistol") || n.Contains("gun") || n.Contains("boomerang") || n.Contains("bumerang"))
                return true;
        }

        GunAttack activeGun = playerTransform.GetComponentInChildren<GunAttack>(false);
        if (activeGun != null && activeGun.isActiveAndEnabled) return true;
        BoomerangWeapon activeBoom = playerTransform.GetComponentInChildren<BoomerangWeapon>(false);
        if (activeBoom != null && activeBoom.isActiveAndEnabled) return true;

        return false;
    }

    /// <summary>
    /// Intercepta um golpe recebido na Fase 3:
    ///  • Retorna 0 se o Boss bloqueou perfeitamente ou esquivou (nega o dano e roda a animação).
    ///  • Retorna dano aumentado (+35% crítico) se o Boss tentou bloquear mas ERROU O TIMING (abre punição!).
    ///  • Retorna damage inalterado na maioria dos golpes (cooldown longo e chance equilibrada para surpreender sem ser roubado).
    /// </summary>
    public int TryInterceptPhase3IncomingHit(int damage, bool isProjectile, out bool forceGuardBreakCrit)
    {
        forceGuardBreakCrit = false;
        if (CurrentPhase != 3 || IsDead || IsStunned || isVulnerableCoreExposed) return damage;
        if (damage <= 0) return damage;

        if (phase3IsDodging)
        {
            return 0;
        }

        // Se está na brevíssima janela ativa de um bloqueio perfeito (0.24s), bloqueia também golpes simultâneos do mesmo frame
        if (Time.time < phase3ActiveBlockWindowEndTime)
        {
            SpawnPhase3CombatCallout("BLOQUEADO!", new Color(0.50f, 0.96f, 1f));
            return 0;
        }

        // Só reage defensivamente quando está livre (não interrompe ataques, canalizações nem Taunt!) e fora de cooldown
        if (!CanInitiateAction || isAttacking || isCastingSpell || phase3IsChannelingBurrow || phase3IsTaunting)
            return damage;
        if (Time.time < punishWindowEndTime || Time.time < phase3DefensiveReactionCooldownEndTime)
            return damage;

        float distToPlayer = playerTransform != null
            ? Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), new Vector3(playerTransform.position.x, 0f, playerTransform.position.z))
            : 5f;

        // 1. DODGE — exclusivo contra arma à distância (Pistola ou Bumerangue) ou projétil!
        bool playerRanged = isProjectile || IsPlayerUsingRangedWeapon();
        if (playerRanged && distToPlayer >= 3.2f && UnityEngine.Random.value < 0.24f)
        {
            phase3DefensiveReactionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 6.0f : 7.8f);
            activeActionCoroutine = StartCoroutine(Phase3DodgeRoutine());
            return 0;
        }

        // 2. BLOCKING 1 (Dir->Esq) ou BLOCKING 2 (Esq->Dir) — 18% de chance surpresa, mas com 30% de chance do Boss ERRAR O TIMING!
        if (UnityEngine.Random.value < 0.18f)
        {
            phase3DefensiveReactionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 6.2f : 8.0f);

            // Escolhe o braço pelo lado do jogador em relação ao Boss (ou alterna se estiver de frente)
            bool useRightBlock = !phase3LastBlockWasRight;
            if (playerTransform != null)
            {
                Vector3 localPlayer = transform.InverseTransformPoint(playerTransform.position);
                if (Mathf.Abs(localPlayer.x) > 0.65f)
                    useRightBlock = localPlayer.x >= 0f;
            }
            phase3LastBlockWasRight = useRightBlock;

            bool mistimedBlock = UnityEngine.Random.value < 0.30f; // 30% erra o timing -> guarda quebrada e punível!
            if (mistimedBlock)
            {
                forceGuardBreakCrit = true;
                ApplyPoiseDamage(85f);
                // Se os 85 de Postura quebraram o Poise do Boss (entrando em Stun), NÃO sobrescreve o Stun!
                if (!IsStunned && !IsDead)
                {
                    activeActionCoroutine = StartCoroutine(Phase3BlockRoutine(useRightBlock, guardBroken: true));
                }
                return Mathf.Max(damage + 5, Mathf.RoundToInt(damage * 1.35f));
            }
            else
            {
                phase3ActiveBlockWindowEndTime = Time.time + 0.24f;
                activeActionCoroutine = StartCoroutine(Phase3BlockRoutine(useRightBlock, guardBroken: false));
                return 0;
            }
        }

        return damage;
    }

    public void PerformPhase3BlockForSandbox(bool useRightBlock, bool guardBroken = false)
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3BlockRoutine(useRightBlock, guardBroken));
    }

    private IEnumerator Phase3BlockRoutine(bool useRightBlock, bool guardBroken)
    {
        isAttacking = true;
        isSprinting = false;
        string stateName = useRightBlock ? "BlockRight" : "BlockLeft";
        BeginDebugAttackTracking(guardBroken ? $"Fase 3: {stateName} (ERROU TIMING!)" : $"Fase 3: {stateName} (BLOQUEIO!)");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }

        if (playerTransform != null)
        {
            Vector3 look = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
            if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
        }

        if (animator != null)
        {
            animator.speed = guardBroken ? 0.80f : 1.25f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash(stateName)))
            {
                animator.ResetTrigger(stateName);
                animator.SetTrigger(stateName);
                animator.Play(stateName, 0, 0f);
            }
        }

        try
        {
            Vector3 impactPos = transform.position + Vector3.up * 1.75f + transform.forward * 1.05f;
            if (guardBroken)
            {
                // Errou o timing! Faíscas vermelhas/douradas + abertura para o player punir por 0.90s!
                VFXManager.Play(VFXType.ImpactEyeCandy, impactPos, Quaternion.identity);
                VFX_BossShockwave.CriarEfeitoOndaDeChoque(impactPos, 2.4f, new Color(1f, 0.30f, 0.18f, 0.95f), new Color(1f, 0.78f, 0.15f, 0f), 0.25f, 0.45f);
                SpawnPhase3CombatCallout("GUARDA QUEBRADA!", new Color(1f, 0.42f, 0.22f));
                TriggerCameraShake(0.24f, 0.16f);
                isRecovering = true;
                yield return new WaitForSeconds(0.95f);
            }
            else
            {
                // Bloqueio perfeito! Faíscas esmeralda-ciano + escudo de guarda + som seco!
                VFXManager.Play(VFXType.BossSwipeImpact, impactPos, Quaternion.LookRotation(transform.forward, Vector3.up));
                VFX_BossShockwave.CriarEfeitoOndaDeChoque(impactPos, 2.2f, new Color(0.35f, 1f, 0.75f, 0.95f), new Color(0.15f, 0.65f, 1f, 0f), 0.22f, 0.40f);
                if (bossAudio != null) bossAudio.PlayAttackSwing("bossSwipe");
                SpawnPhase3CombatCallout("BLOQUEADO!", new Color(0.45f, 1f, 0.85f));
                TriggerCameraShake(0.16f, 0.10f);
                yield return StartCoroutine(WaitForAnimatorStateToFinish(stateName, 1.15f));
            }
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isAttacking = false;
            activeActionCoroutine = null;
            meleeTimer = guardBroken ? 0.85f : 0.45f;
            globalActionCooldownEndTime = Time.time + (guardBroken ? 0.85f : 0.35f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    public void PerformPhase3DodgeForSandbox()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3DodgeRoutine());
    }

    private IEnumerator Phase3DodgeRoutine()
    {
        isAttacking = true;
        isSprinting = false;
        BeginDebugAttackTracking("Fase 3: Dodge (vs Ranged)");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }

        Vector3 toPlayer = playerTransform != null
            ? Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up)
            : transform.forward;
        if (toPlayer.sqrMagnitude < 0.01f) toPlayer = transform.forward;
        toPlayer.Normalize();
        transform.rotation = Quaternion.LookRotation(toPlayer, Vector3.up);

        // Escolhe lado da esquiva com espaço livre no NavMesh
        Vector3 rightDir = Vector3.Cross(Vector3.up, toPlayer).normalized;
        float sideSign = (UnityEngine.Random.value < 0.5f) ? 1f : -1f;
        Vector3 desiredDest = transform.position + rightDir * (sideSign * 3.8f);
        if (!NavMesh.SamplePosition(desiredDest, out NavMeshHit hit1, 1.8f, NavMesh.AllAreas))
        {
            sideSign = -sideSign;
            desiredDest = transform.position + rightDir * (sideSign * 3.8f);
            if (NavMesh.SamplePosition(desiredDest, out NavMeshHit hit2, 2.5f, NavMesh.AllAreas))
                desiredDest = hit2.position;
            else
                desiredDest = transform.position;
        }
        else
        {
            desiredDest = hit1.position;
        }
        desiredDest = ResolveGroundPosition(desiredDest, transform.position.y);

        if (animator != null)
        {
            animator.speed = 1.35f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("Dodge")))
            {
                animator.ResetTrigger("Dodge");
                animator.SetTrigger("Dodge");
                animator.Play("Dodge", 0, 0f);
            }
        }

        try
        {
            phase3IsDodging = true;
            if (health != null) health.isInvulnerable = true;

            // Deixa um rastro fantasma rápido + texto "ESQUIVOU!"
            SpawnMirrorHuntHologram(transform.position, transform.rotation, 0.38f, new Color(0.28f, 1f, 0.45f, 0.55f), 0.55f, isDecoy: true);
            VFXManager.Play(VFXType.CocoonLeavesBurst, transform.position + Vector3.up * 1.0f, Quaternion.identity);
            SpawnPhase3CombatCallout("ESQUIVOU!", new Color(0.45f, 1f, 0.45f));
            PlayRefractionSound();

            Vector3 startPos = transform.position;
            float elapsed = 0f;
            const float dashDur = 0.34f;
            while (elapsed < dashDur)
            {
                if (IsDead || IsStunned) yield break;
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / dashDur);
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                Vector3 next = Vector3.Lerp(startPos, desiredDest, ease);
                if (agent != null && agent.enabled) agent.Warp(next);
                else transform.position = next;

                if (playerTransform != null)
                {
                    Vector3 aim = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                    if (aim.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(aim.normalized, Vector3.up);
                }
                yield return null;
            }

            phase3IsDodging = false;
            if (health != null && !IsDead && !isInvulnerableDuringTransition) health.isInvulnerable = false;

            yield return StartCoroutine(WaitForAnimatorStateToFinish("Dodge", 0.90f));
        }
        finally
        {
            phase3IsDodging = false;
            if (health != null && !IsDead && !isInvulnerableDuringTransition) health.isInvulnerable = false;
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isAttacking = false;
            activeActionCoroutine = null;
            meleeTimer = 0.40f;
            globalActionCooldownEndTime = Time.time + 0.35f;
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private void SpawnPhase3CombatCallout(string message, Color color)
    {
        StartCoroutine(Phase3FloatingCalloutRoutine(message, color, transform.position + Vector3.up * 3.1f));
    }

    private IEnumerator Phase3FloatingCalloutRoutine(string message, Color color, Vector3 startPos)
    {
        GameObject go = new GameObject("BossPhase3Callout");
        go.transform.position = startPos;
        TextMesh tm = go.AddComponent<TextMesh>();
        tm.text = message;
        tm.fontSize = 36;
        tm.characterSize = 0.14f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.fontStyle = FontStyle.Bold;
        tm.color = color;

        float elapsed = 0f;
        const float dur = 0.95f;
        while (elapsed < dur && go != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            go.transform.position = startPos + Vector3.up * (t * 1.45f);
            Camera cam = Camera.main;
            if (cam != null)
                go.transform.rotation = Quaternion.LookRotation(go.transform.position - cam.transform.position, Vector3.up);
            tm.color = new Color(color.r, color.g, color.b, 1f - t * t);
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    // =====================================================
    // SISTEMA DE ÁUDIO & SONS DO BOSS
    // =====================================================

    public void PlaySound(AudioClip clip, float volumeMultiplier = 1.0f, float pitchMin = 0.95f, float pitchMax = 1.05f)
    {
        if (clip == null) return;

        if (bossAudioSource == null)
        {
            bossAudioSource = GetComponent<AudioSource>();
            if (bossAudioSource == null)
            {
                bossAudioSource = gameObject.AddComponent<AudioSource>();
                bossAudioSource.spatialBlend = 1f;
                bossAudioSource.minDistance = 5f;
                bossAudioSource.maxDistance = 35f;
                bossAudioSource.rolloffMode = AudioRolloffMode.Linear;
            }
        }

        if (GlobalAudioManager.Instance != null && GlobalAudioManager.Instance.sfxGroup != null && bossAudioSource.outputAudioMixerGroup == null)
        {
            bossAudioSource.outputAudioMixerGroup = GlobalAudioManager.Instance.sfxGroup;
        }

        bossAudioSource.pitch = UnityEngine.Random.Range(pitchMin, pitchMax);
        bossAudioSource.PlayOneShot(clip, Mathf.Clamp01(bossAudioMasterVolume * volumeMultiplier));
    }

    public void PlayStompSound() => PlaySound(stompSound, 1f, 0.92f, 1.04f);
    public void PlayJumpSound() => PlaySound(jumpSound, 1f, 0.90f, 1.05f);
    public void PlayPillarSummonSound() => PlaySound(pillarSummonSound, 1f, 0.95f, 1.05f);
    public void PlaySuperAttack360Sound() => PlaySound(superAttack360Sound, 1.1f, 0.92f, 1.04f);
    public void PlayPowerUpSound() => PlaySound(powerUpSound, 1f, 0.95f, 1.05f);
    public void PlayRefractionSound() => PlaySound(refractionSound, 1f, 0.95f, 1.05f);
    public void PlayPhase1To2Sound() => PlaySound(phaseTransition1To2Sound, 1.1f, 0.95f, 1.05f);
    public void PlayPhase2To3Sound() => PlaySound(phaseTransition2To3Sound, 1.1f, 0.95f, 1.05f);
    public void PlayAcidSpitSound() => PlaySound(acidSpitSound, 1f, 0.95f, 1.08f);
    public void PlayDeathSound() => PlaySound(deathSound, 1.1f, 0.95f, 1.02f);

    public void PlayHitSound()
    {
        if (Time.time - lastHitSoundTime < 0.1f) return;
        lastHitSoundTime = Time.time;

        if (hitSounds != null && hitSounds.Length > 0)
        {
            AudioClip clip = hitSounds[UnityEngine.Random.Range(0, hitSounds.Length)];
            if (clip != null) { PlaySound(clip, 1f, 0.92f, 1.08f); return; }
        }
        if (hitSound != null)
        {
            PlaySound(hitSound, 1f, 0.92f, 1.08f);
        }
    }

    public void PlayFootstepSound()
    {
        if (walkSounds != null && walkSounds.Length > 0)
        {
            AudioClip clip = walkSounds[UnityEngine.Random.Range(0, walkSounds.Length)];
            if (clip != null) { PlaySound(clip, 0.65f, 0.90f, 1.10f); return; }
        }
        if (walkSound != null)
        {
            PlaySound(walkSound, 0.65f, 0.90f, 1.10f);
        }
    }

    // =====================================================
    // API PÚBLICA
    // =====================================================

    // Colisão sólida: o Boss possui Rigidbody de 5000kg e CapsuleCollider ativo, agindo como uma parede sólida contra o player.

    /// <summary>
    /// Dispara uma das animações de magia/spell do Boss (ex: invocação de pilares).
    /// Congela a movimentação 100% durante o feitiço.
    /// </summary>
    /// <summary>
    /// Dispara uma das animações de magia/spell do Boss (ex: invocação de pilares).
    /// Congela a movimentação 100% durante o feitiço.
    /// </summary>
    public void TriggerSpellAnimation()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }
        if (animator == null) return;

        FreezeMovementForSpell(1.8f);

        animator.ResetTrigger("bossSwipe");
        animator.ResetTrigger("bossPunch");
        animator.ResetTrigger("bossStomp");
        animator.ResetTrigger("bossJumpAttack");
        animator.ResetTrigger("bossLowAttack");
        animator.ResetTrigger("bossUpAttack");

        bool triggered = false;
        if (animator.parameters != null)
        {
            foreach (var p in animator.parameters)
            {
                if (p.name == "Spell" || p.name == "bossSpell")
                {
                    animator.SetTrigger(p.name);
                    triggered = true;
                    break;
                }
            }
        }

        if (!triggered)
        {
            try { animator.SetTrigger("Spell"); } catch { }
        }

        if (animator.HasState(0, Animator.StringToHash("SpellGround")))
        {
            animator.Play("SpellGround", 0, 0f);
        }
        else if (animator.HasState(0, Animator.StringToHash("Spell")))
        {
            animator.Play("Spell", 0, 0f);
        }

        if (showDebugLog) Debug.Log("[BossController] 🪄 Feitiço de Chão (SpellGround) executado!");
    }

    /// <summary>
    /// Dispara a invocação de pilares/feitiço no solo.
    /// Executa a animação SpellGround e invoca os pilares de cristal ao redor do alvo.
    /// </summary>
    public void TriggerPillarSummon()
    {
        TriggerSpellAnimation();
        PlayPillarSummonSound();

        BossPhase1_MestreDoSolo mestre = GetComponent<BossPhase1_MestreDoSolo>();
        if (mestre != null)
        {
            mestre.InvocarPrisaoForcado(bypassActionCheck: true, forceClearOld: true);
        }
    }

    /// <summary>
    /// Congela a movimentação do Boss 100% (agent.speed = 0) durante o cast de feitiços.
    /// </summary>
    public void FreezeMovementForSpell(float duration = 1.8f)
    {
        if (spellFreezeCoroutine != null) StopCoroutine(spellFreezeCoroutine);
        spellFreezeCoroutine = StartCoroutine(SpellFreezeRoutine(duration));
    }

    private IEnumerator SpellFreezeRoutine(float duration)
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) yield break;

        // Congela 100% a movimentação do NavMeshAgent durante o feitiço
        agent.speed = 0f;
        agent.velocity = Vector3.zero;
        agent.isStopped = true;

        yield return new WaitForSeconds(duration);

        if (agent != null && agent.enabled && agent.isOnNavMesh && !IsStunned && !IsDead && CanInitiateAction && !OverrideMovement)
        {
            // Restaura a movimentação e velocidade normal se o Boss estiver livre e não congelado por testes
            agent.speed = GetEffectiveMoveSpeed(sprinting: false);
            agent.isStopped = false;
        }
        spellFreezeCoroutine = null;
    }

    private float GetEffectiveMoveSpeed(bool sprinting)
    {
        float baseVal = phaseConfig != null
            ? (sprinting ? phaseConfig.sprintSpeed : phaseConfig.baseSpeed)
            : (sprinting ? 8.5f : 4.8f);

        float mult = endlessSpeedMultiplier;
        if (CurrentPhase == 3 && phase3Modifiers != null && phase3Modifiers.IsPhase3Active)
        {
            mult *= phase3Modifiers.speedMultiplier;
        }
        if (IsInvisible)
        {
            mult *= 1.35f;
        }
        return baseVal * mult;
    }

    /// <summary>
    /// Dispara a animação PowerUP durante a transição de Fase.
    /// O Boss fica INVULNERÁVEL e 100% CONGELADO no lugar durante toda a animação.
    /// </summary>
    public void TriggerPowerUP(float invulnerabilityDuration = 2.5f)
    {
        if (powerUpSound != null) PlayPowerUpSound();
        else if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();
        DesativarTodosOsTrails();
        isCastingSpell = true;
        isSprinting = false;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.speed = 0f;
        }
        if (powerUpCoroutine != null) StopCoroutine(powerUpCoroutine);
        powerUpCoroutine = StartCoroutine(PowerUPInvulnerabilityRoutine(invulnerabilityDuration));
    }

    private IEnumerator PowerUPInvulnerabilityRoutine(float duration)
    {
        isCastingSpell = true;
        isInvulnerableDuringTransition = true;
        isSprinting = false;
        DesativarTodosOsTrails();
        if (health != null) health.isInvulnerable = true;

        try
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                agent.speed = 0f;
            }

            if (animator != null)
            {
                animator.SetBool("IsWalking", false);
                animator.SetBool("isSprinting", false);
                animator.SetFloat("Speed", 0f);
                animator.ResetTrigger("bossSwipe");
                animator.ResetTrigger("bossPunch");
                animator.ResetTrigger("bossJumpAttack");
                animator.ResetTrigger("bossStomp");
                animator.SetTrigger("PowerUp");
                animator.Play("PowerUp", 0, 0f);
            }

            // Pulso cinematográfico curto (0.65s reais a 0.35x) em vez de prender o player em slow-mo por 2.5s inteiros
            float slowMoDuration = Mathf.Min(0.65f, duration * 0.4f);
            if (Time.timeScale > 0.001f)
            {
                Time.timeScale = 0.35f;
                Time.fixedDeltaTime = 0.02f * Time.timeScale;
            }
            VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.5f, Quaternion.identity, 1.0f, powerUpImpactFrameSpeed);

            if (showDebugLog) Debug.Log($"[BossController] 🛡️⚡ Boss em POWERUP: Impacto cinematográfico ({slowMoDuration:F2}s) + invulnerabilidade por {duration:F1}s!");

            float timer = 0f;
            bool slowMoRestored = false;
            while (timer < duration && !IsDead)
            {
                // Respeita pausa do jogo (Time.timeScale == 0)
                if (Time.timeScale > 0.001f)
                {
                    timer += Time.unscaledDeltaTime;
                    if (!slowMoRestored && timer >= slowMoDuration)
                    {
                        RestoreTimeScaleIfNotPaused();
                        slowMoRestored = true;
                    }
                }
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.velocity = Vector3.zero;
                }
                yield return null;
            }
        }
        finally
        {
            RestoreTimeScaleIfNotPaused();
            if (health != null && !IsDead) health.isInvulnerable = false;
            isInvulnerableDuringTransition = false;
            isCastingSpell = false;
            powerUpCoroutine = null;

            if (agent != null && agent.enabled && agent.isOnNavMesh && !IsStunned && !IsDead && CanInitiateAction && !OverrideMovement)
            {
                agent.speed = GetEffectiveMoveSpeed(sprinting: false);
                agent.isStopped = false;
            }
        }

        if (showDebugLog) Debug.Log("[BossController] ⚔️ PowerUP encerrado! Combate da Fase 2 liberado.");
    }

    /// <summary>
    /// Ataque Mímico do Golem (SimpleCast): invoca um raio RÁPIDO do céu diretamente no jogador (0.45s de telegrafagem).
    /// </summary>
    public void PerformGolemStunCast(Vector3 targetPosition = default, float stunRadius = 5.0f, float stunDuration = 2.5f, float telegraphTime = 0.45f)
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(GolemStunCastRoutine(stunRadius, stunDuration, telegraphTime));
    }

    private Vector3 ResolveGroundPosition(Vector3 worldPos, float fallbackY)
    {
        if (Physics.Raycast(new Vector3(worldPos.x, fallbackY + 3.0f, worldPos.z), Vector3.down, out RaycastHit hit, 10.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!hit.collider.CompareTag("Player") && !hit.collider.CompareTag("Enemy"))
            {
                return hit.point;
            }
        }
        return new Vector3(worldPos.x, fallbackY, worldPos.z);
    }

    private IEnumerator GolemStunCastRoutine(float stunRadius, float stunDuration, float telegraphTime)
    {
        isCastingSpell = true;
        bool prevUpdateRotation = true;
        int castPhase = CurrentPhase;

        if (agent != null && agent.enabled)
        {
            prevUpdateRotation = agent.updateRotation;
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        isSprinting = false;
        if (animator != null)
        {
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
        }

        try
        {
            float effTelegraph = Mathf.Max(0.80f, telegraphTime);
            FreezeMovementForSpell(effTelegraph + 1.10f);

            if (playerTransform == null) playerTransform = FindPlayerTransform();

            // Vira o Boss UMA VEZ para encarar o player no início do cast e TRAVA imóvel até o fim da conjuração!
            if (playerTransform != null && CurrentPhase >= 2)
            {
                Vector3 lookDir = (playerTransform.position - transform.position);
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(lookDir);
            }

            if (animator != null && CurrentPhase >= 2)
            {
                animator.ResetTrigger("SimpleCast");
                animator.SetTrigger("SimpleCast");
            }

            Vector3 targetPos = (playerTransform != null) ? playerTransform.position : transform.position + transform.forward * 4f;
            float fallbackY = playerTransform != null ? playerTransform.position.y : transform.position.y;
            Vector3 groundPos = ResolveGroundPosition(targetPos, fallbackY);

            if (showGroundTelegraphs && stunMarkerPrefab != null)
            {
                skyStunMarker = Instantiate(stunMarkerPrefab, groundPos + Vector3.up * 0.06f, Quaternion.Euler(90, 0, 0));
                skyStunMarker.transform.localScale = new Vector3(stunRadius * 2f, stunRadius * 2f, 1f);
            }

            // Usa exatamente o mesmo VFX cinematográfico do Golem (marca limpa no chão + fio guia + feixe do céu + cratera de impacto)
            StunBeam beamTemplate = stunBeamPrefab != null ? stunBeamPrefab.GetComponent<StunBeam>() : null;
            Color bossStunColor = new Color(0.68f, 0.24f, 0.98f, 1f);
            if (beamTemplate != null)
            {
                skyStunVfx = beamTemplate.SpawnSkyStunAnticipation(groundPos, stunRadius, effTelegraph, bossStunColor);
            }
            else
            {
                skyStunVfx = GolemSkyStunVFX.SpawnAnticipation(
                    groundPos,
                    stunRadius,
                    effTelegraph,
                    26f,
                    bossStunColor,
                    new Color(0.45f, 0.16f, 0.88f, 1f),
                    new Color(0.95f, 0.85f, 1.0f, 1f),
                    null, null, null, null, null, null, null, null
                );
            }

            // Rastreamento suave nos primeiros 45% (igual ao Golem), depois TRAVA no chão para esquiva justa!
            float lockTime = effTelegraph * 0.45f;
            bool locked = false;
            float elapsed = 0f;
            while (elapsed < effTelegraph)
            {
                if (IsDead || IsStunned || CurrentPhase != castPhase || skyStunVfx == null || !skyStunVfx.IsAnticipating) yield break;

                elapsed += Time.deltaTime;
                if (playerTransform == null) playerTransform = FindPlayerTransform();

                if (elapsed < lockTime && playerTransform != null)
                {
                    Vector3 desired = ResolveGroundPosition(playerTransform.position, playerTransform.position.y);
                    Vector3 flatCur = new Vector3(groundPos.x, 0f, groundPos.z);
                    Vector3 flatDes = new Vector3(desired.x, 0f, desired.z);
                    Vector3 movedFlat = Vector3.MoveTowards(flatCur, flatDes, 6.2f * Time.deltaTime);
                    groundPos = ResolveGroundPosition(new Vector3(movedFlat.x, desired.y, movedFlat.z), desired.y);

                    skyStunVfx.UpdateTargetPosition(groundPos);
                    if (skyStunMarker != null) skyStunMarker.transform.position = groundPos + Vector3.up * 0.06f;
                }
                else if (!locked)
                {
                    locked = true;
                    skyStunVfx.MarkLockedOn();
                }

                // Boss permanece 100% parado e sem girar durante todo o CastSpell!
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.velocity = Vector3.zero;
                }
                yield return null;
            }

            if (skyStunMarker != null) { Destroy(skyStunMarker); skyStunMarker = null; }
            if (IsDead || IsStunned || CurrentPhase != castPhase || skyStunVfx == null || !skyStunVfx.IsAnticipating) yield break;

            // Impacto sincronizado: feixe do céu + cratera/marca persistente no chão + som + stun na área exata
            skyStunVfx.TriggerImpact();
            skyStunVfx = null;
            if (stompSound != null) PlaySound(stompSound, 0.85f, 1.05f, 1.18f);
            else if (bossAudio != null) bossAudio.PlaySpellCast();

            TriggerCameraShake(0.28f, 0.16f);
            bool caughtPlayer = StunBeam.ApplyStunInArea(groundPos, stunRadius, stunDuration);

            if (showDebugLog) Debug.Log($"[BossController] ⚡ Stun do céu (estilo Golem) atingiu o solo em {groundPos}! Acertou player: {caughtPlayer}");

            // COMBO DO STUN: se o player foi pego pelo stun, o Boss executa um ataque punitivo imediato!
            if (caughtPlayer && !IsDead && !IsStunned)
            {
                if (CurrentPhase == 1)
                {
                    BossPhase1_MestreDoSolo mestre = GetComponent<BossPhase1_MestreDoSolo>();
                    if (mestre != null)
                    {
                        mestre.ExecutarComboPunicaoStun(groundPos);
                    }
                    yield return new WaitForSeconds(0.95f);
                }
                else
                {
                    // Fase 2 / Fase 3: aguarda breve conclusão do gesto de cast e libera punição imediata!
                    meleeTimer = 0f;
                    nextTeleportAllowedTime = 0f;
                    yield return new WaitForSeconds(0.35f);
                }
            }
            else
            {
                // Mantém o Boss parado até finalizar a animação de CastSpell completamente
                yield return StartCoroutine(WaitForAnimatorStateToFinish("SpellStunSimple", 1.8f));
            }
        }
        finally
        {
            CancelSkyStunTelegraph();

            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (CurrentPhase >= 3 ? 1.15f : 1.65f);
            if (meleeTimer < 1.25f) meleeTimer = 1.25f;
            if (animator != null) animator.speed = 1.0f;
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = prevUpdateRotation;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                {
                    agent.isStopped = false;
                }
            }
        }
    }

    /// <summary>
    /// Super Ataque Devastador (BossSpellWide): Invoca uma formação massiva de espinhos de cristal em onda 360° com telegrafagem.
    /// </summary>
    public void PerformBossSpellWide(int forcedMode = -1)
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(BossSpellWideRoutine(forcedMode));
    }

    /// <summary>
    /// Garante que o Boss permanece 100% IMÓVEL até o estado atual do Animator terminar de verdade
    /// (ou voltar para BossIdle / Idle), eliminando deslocamento prematuro no fim de qualquer animação!
    /// </summary>
    private IEnumerator WaitForAnimatorStateToFinish(string stateName, float maxWait = 2.4f)
    {
        if (animator == null) yield break;

        float elapsed = 0f;
        // Aguarda 1 frame para o Animator registrar o estado novo caso tenha acabado de dar Play()
        yield return null;

        while (elapsed < maxWait)
        {
            if (IsDead || IsStunned) yield break;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }

            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
            bool isIdle = st.IsName("BossIdle") || st.IsName("Idle");
            bool isTarget = string.IsNullOrEmpty(stateName) || st.IsName(stateName);

            if (isIdle && !animator.IsInTransition(0))
            {
                break;
            }
            if (isTarget && !animator.IsInTransition(0) && st.normalizedTime >= 0.95f)
            {
                break;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }
    }

    private IEnumerator BossSpellWideRoutine(int forcedMode = -1)
    {
        isCastingSpell = true;
        // 3 variações ricas: 0 = Tempestade Aleatória (45%), 1 = 3 Anéis Rápidos (30%), 2 = Estrela 6 Pontas (25%)
        int spikeMode;
        if (forcedMode >= 0 && forcedMode <= 2)
        {
            spikeMode = forcedMode;
        }
        else
        {
            float variantRoll = UnityEngine.Random.value;
            spikeMode = variantRoll < 0.45f ? 0 : (variantRoll < 0.75f ? 1 : 2);
        }

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
        }

        List<GameObject> activeTelegraphs = new List<GameObject>();
        List<Transform> activeSpikes = new List<Transform>();

        try
        {
            if (animator != null)
            {
                animator.speed = 1.0f;
                animator.ResetTrigger("bossSwipe");
                animator.ResetTrigger("bossPunch");
                animator.ResetTrigger("bossStomp");
                animator.ResetTrigger("bossJumpAttack");
                animator.ResetTrigger("SimpleCast");
                animator.ResetTrigger("Spell");
                animator.ResetTrigger("BossSpellWide");
                animator.SetTrigger("BossSpellWide");
                animator.Play("SpellWide", 0, 0f);
            }
            PlaySuperAttack360Sound();

            GameObject prefabUse = wideSpinhoPrefab;
            if (prefabUse == null)
            {
                BossPhase1_MestreDoSolo mestre = GetComponent<BossPhase1_MestreDoSolo>();
                if (mestre != null && mestre.espinhoPrefab != null)
                    prefabUse = mestre.espinhoPrefab;
            }

            Vector3 centerPos = ResolveGroundPosition(transform.position, transform.position.y);

            if (spikeMode == 0)
            {
                // VARIAÇÃO 1 — TEMPESTADE ALEATÓRIA CLÁSSICA (28 espinhos mais altos pela arena toda, 3.2m–14.5m)
                if (showDebugLog) Debug.Log("[BossController] 🌪️ Espinhos: TEMPESTADE ALEATÓRIA CLÁSSICA (28 espinhos)!");

                List<Vector3> randomSpikes = new List<Vector3>();
                int attempts = 0;
                while (randomSpikes.Count < 28 && attempts < 300)
                {
                    attempts++;
                    float radius = UnityEngine.Random.Range(3.2f, 14.5f);
                    float angle = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
                    Vector3 cand = ResolveGroundPosition(centerPos + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius), centerPos.y);

                    bool overlap = false;
                    for (int j = 0; j < randomSpikes.Count; j++)
                    {
                        if (Vector3.Distance(randomSpikes[j], cand) < 2.95f) { overlap = true; break; }
                    }
                    if (!overlap) randomSpikes.Add(cand);
                }

                foreach (Vector3 p in randomSpikes)
                    activeTelegraphs.Add(CreateSpikePointRing(p, 2.05f, new Color(0.98f, 0.20f, 0.48f, 0.94f)));
                TriggerCameraShake(0.28f, 0.14f);
                yield return new WaitForSeconds(0.62f);

                if (IsDead || IsStunned) yield break;
                ClearGameObjectList(activeTelegraphs);

                // Ergue os espinhos e MANTÉM NO CHÃO até o Boss abrir os braços no fim da animação SpellWide!
                yield return StartCoroutine(EruptSpikeWaveOnly(prefabUse, centerPos, randomSpikes, activeSpikes));
                yield return StartCoroutine(WaitForSpellWideArmsFling(minHoldTime: 1.45f, maxWaitTime: 2.35f));
                ShatterAllTrackedSpikesCosmetically(activeSpikes);
            }
            else if (spikeMode == 1)
            {
                // VARIAÇÃO 2 — 3 ANÉIS ORGÂNICOS/ALEATÓRIOS EXPANSIVOS (4.2m -> 8.4m -> 12.6m com jitter natural!)
                if (showDebugLog) Debug.Log("[BossController] 💍 Espinhos: 3 ANÉIS ORGÂNICOS EXPANSIVOS (até 12.6m)!");

                List<Vector3> ring1 = BuildOrganicRingSpikePositions(centerPos, 4.2f, 9, 0.85f);
                List<Vector3> ring2 = BuildOrganicRingSpikePositions(centerPos, 8.4f, 14, 1.05f);
                List<Vector3> ring3 = BuildOrganicRingSpikePositions(centerPos, 12.6f, 18, 1.15f);

                foreach (Vector3 p in ring1)
                    activeTelegraphs.Add(CreateSpikePointRing(p, 2.05f, new Color(1f, 0.22f, 0.52f, 0.94f)));
                TriggerCameraShake(0.20f, 0.10f);
                yield return new WaitForSeconds(0.46f);
                if (IsDead || IsStunned) yield break;

                ClearGameObjectList(activeTelegraphs);
                foreach (Vector3 p in ring2)
                    activeTelegraphs.Add(CreateSpikePointRing(p, 2.05f, new Color(0.20f, 0.92f, 1f, 0.94f)));
                StartCoroutine(EruptSpikeWaveOnly(prefabUse, centerPos, ring1, activeSpikes));
                yield return new WaitForSeconds(0.40f);
                if (IsDead || IsStunned) yield break;

                ClearGameObjectList(activeTelegraphs);
                foreach (Vector3 p in ring3)
                    activeTelegraphs.Add(CreateSpikePointRing(p, 2.05f, new Color(0.75f, 0.25f, 1f, 0.94f)));
                StartCoroutine(EruptSpikeWaveOnly(prefabUse, centerPos, ring2, activeSpikes));
                yield return new WaitForSeconds(0.40f);
                if (IsDead || IsStunned) yield break;

                ClearGameObjectList(activeTelegraphs);
                yield return StartCoroutine(EruptSpikeWaveOnly(prefabUse, centerPos, ring3, activeSpikes));

                // Mantém todos os 3 anéis no chão e explode TODOS juntos quando o Boss abre os braços no fim de SpellWide!
                yield return StartCoroutine(WaitForSpellWideArmsFling(minHoldTime: 0.95f, maxWaitTime: 1.95f));
                ShatterAllTrackedSpikesCosmetically(activeSpikes);
            }
            else
            {
                // VARIAÇÃO 3 — ESTRELA DE 6 PONTAS LONGA & ALTA (6 fileiras até 13.2m!)
                if (showDebugLog) Debug.Log("[BossController] ✴️ Espinhos: ESTRELA DE 6 PONTAS LONGA (até 13.2m)!");

                Vector3 toPlayer = playerTransform != null
                    ? Vector3.ProjectOnPlane(playerTransform.position - centerPos, Vector3.up)
                    : transform.forward;
                float baseAng = toPlayer.sqrMagnitude > 0.01f
                    ? Mathf.Atan2(toPlayer.z, toPlayer.x) * Mathf.Rad2Deg
                    : 0f;

                List<Vector3> starSpikes = new List<Vector3>();
                for (int arm = 0; arm < 6; arm++)
                {
                    float rad = (baseAng + arm * 60f) * Mathf.Deg2Rad;
                    Vector3 dir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                    for (int step = 1; step <= 5; step++)
                    {
                        float dist = 2.6f + (step - 1) * 2.65f;
                        Vector3 raw = centerPos + dir * dist;
                        starSpikes.Add(ResolveGroundPosition(raw, centerPos.y));
                    }
                }

                foreach (Vector3 p in starSpikes)
                    activeTelegraphs.Add(CreateSpikePointRing(p, 2.00f, new Color(0.95f, 0.25f, 0.65f, 0.94f)));

                TriggerCameraShake(0.24f, 0.12f);
                yield return new WaitForSeconds(0.54f);

                if (IsDead || IsStunned) yield break;
                ClearGameObjectList(activeTelegraphs);

                yield return StartCoroutine(EruptSpikeWaveOnly(prefabUse, centerPos, starSpikes, activeSpikes));
                yield return StartCoroutine(WaitForSpellWideArmsFling(minHoldTime: 1.45f, maxWaitTime: 2.35f));
                ShatterAllTrackedSpikesCosmetically(activeSpikes);
            }

            // Garante que a animação SpellWide termine completamente antes do Boss dar qualquer passo!
            yield return StartCoroutine(WaitForAnimatorStateToFinish("SpellWide", 1.8f));
        }
        finally
        {
            ClearGameObjectList(activeTelegraphs);
            for (int i = 0; i < activeSpikes.Count; i++)
            {
                if (activeSpikes[i] != null) Destroy(activeSpikes[i].gameObject);
            }
            activeSpikes.Clear();

            isCastingSpell = false;
            activeActionCoroutine = null;
            phase2SpellCooldownEndTime = Time.time + 6.5f;
            globalActionCooldownEndTime = Time.time + 1.35f;
            meleeTimer = Mathf.Max(meleeTimer, 1.25f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                {
                    agent.isStopped = false;
                }
            }
        }
    }

    private List<Vector3> BuildOrganicRingSpikePositions(Vector3 centerPos, float radius, int count, float radiusJitter)
    {
        List<Vector3> pts = new List<Vector3>(count + 2);
        float baseOffset = UnityEngine.Random.Range(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            float angDeg = baseOffset + (i * (360f / count)) + UnityEngine.Random.Range(-13f, 13f);
            float rad = angDeg * Mathf.Deg2Rad;
            float r = Mathf.Max(2.6f, radius + UnityEngine.Random.Range(-radiusJitter, radiusJitter));
            Vector3 raw = centerPos + new Vector3(Mathf.Cos(rad) * r, 0f, Mathf.Sin(rad) * r);
            pts.Add(ResolveGroundPosition(raw, centerPos.y));
        }
        // 1 a 2 espinhos desgarrados ao redor do anel para visual mais natural/selvagem
        int stray = UnityEngine.Random.Range(1, 3);
        for (int s = 0; s < stray; s++)
        {
            float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float r = Mathf.Max(2.8f, radius + UnityEngine.Random.Range(-1.4f, 1.4f));
            pts.Add(ResolveGroundPosition(centerPos + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r), centerPos.y));
        }
        return pts;
    }

    private IEnumerator EruptSpikeWaveOnly(GameObject prefabUse, Vector3 centerPos, List<Vector3> positions, List<Transform> trackList)
    {
        TriggerCameraShake(0.28f, 0.18f);
        List<Transform> waveSpikes = new List<Transform>(positions.Count);
        List<Vector3> startPositions = new List<Vector3>(positions.Count);

        for (int i = 0; i < positions.Count; i++)
        {
            Vector3 p = positions[i];
            Vector3 startUnder = p + Vector3.down * 3.6f;
            Vector3 outDir = Vector3.ProjectOnPlane(p - centerPos, Vector3.up);
            Quaternion rot = outDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(outDir.normalized) : Quaternion.identity;

            if (prefabUse != null)
            {
                GameObject spikeObj = Instantiate(prefabUse, startUnder, rot);
                // Espinhos bem mais grossos, largos e imponentes (área real muito mais perigosa!)
                Vector3 sc = spikeObj.transform.localScale;
                spikeObj.transform.localScale = new Vector3(sc.x * 1.85f, sc.y * 1.62f, sc.z * 1.85f);

                waveSpikes.Add(spikeObj.transform);
                trackList.Add(spikeObj.transform);
                startPositions.Add(startUnder);

                SpikeDamageDealer dealer = spikeObj.GetComponent<SpikeDamageDealer>();
                if (dealer == null) dealer = spikeObj.AddComponent<SpikeDamageDealer>();
                dealer.damage = Mathf.Min(wideSpikeDamage, 34);
                dealer.eruptionHitRadius = 2.35f;
                dealer.minSolidRadius = 1.20f;
                dealer.maxSolidRadius = 1.95f;
            }
        }

        float elapsed = 0f;
        const float emergeDuration = 0.12f;
        while (elapsed < emergeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / emergeDuration);
            for (int i = 0; i < waveSpikes.Count; i++)
            {
                if (waveSpikes[i] != null)
                    waveSpikes[i].position = Vector3.Lerp(startPositions[i], positions[i], t);
            }
            yield return null;
        }
    }

    /// <summary>
    /// Aguarda o momento exato em que o Boss joga os braços para os lados no fim de SpellWide (~76% do clipe)
    /// para explodir todos os espinhos em sincronia perfeita com a animação!
    /// </summary>
    private IEnumerator WaitForSpellWideArmsFling(float minHoldTime, float maxWaitTime)
    {
        float elapsed = 0f;
        while (elapsed < maxWaitTime)
        {
            if (IsDead || IsStunned) yield break;
            elapsed += Time.deltaTime;

            if (elapsed >= minHoldTime && animator != null)
            {
                AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
                if (!st.IsName("SpellWide") || st.normalizedTime >= 0.76f)
                {
                    break;
                }
            }
            yield return null;
        }
    }

    private void ShatterAllTrackedSpikesCosmetically(List<Transform> trackList)
    {
        TriggerCameraShake(0.22f, 0.12f);
        for (int i = 0; i < trackList.Count; i++)
        {
            if (trackList[i] != null)
            {
                StartCoroutine(ShatterSpikeCosmeticallyRoutine(trackList[i].gameObject));
            }
        }
        trackList.Clear();
    }

    private List<Vector3> BuildRingSpikePositions(Vector3 centerPos, float radius, int count, float angleOffsetDeg)
    {
        List<Vector3> pts = new List<Vector3>(count);
        for (int i = 0; i < count; i++)
        {
            float rad = ((i * (360f / count)) + angleOffsetDeg) * Mathf.Deg2Rad;
            Vector3 raw = centerPos + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            pts.Add(ResolveGroundPosition(raw, centerPos.y));
        }
        return pts;
    }

    private GameObject CreateSpikePointRing(Vector3 groundPos, float radius, Color color)
    {
        // Espinhos surgindo do chão SEMPRE mostram indicador de fissura/erupção no solo (justo e legível!)
        GameObject ind = new GameObject("BossSpikeTelegraphRing");
        ind.transform.position = new Vector3(groundPos.x, groundPos.y + 0.06f, groundPos.z);

        Material sharedSpikeRingMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();

        // 1. Anel externo mostrando exatamente a área de impacto do espinho grosso
        LineRenderer lr = ind.AddComponent<LineRenderer>();
        lr.positionCount = 28;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.startWidth = 0.22f;
        lr.endWidth = 0.22f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        if (sharedSpikeRingMat != null) lr.sharedMaterial = sharedSpikeRingMat;
        lr.startColor = color;
        lr.endColor = color;

        for (int i = 0; i < 28; i++)
        {
            float a = (i / 28f) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }

        // 2. Fissura em X / estrela no centro simulando o solo rachando antes do cristal explodir
        GameObject crackObj = new GameObject("SpikeCrackX");
        crackObj.transform.SetParent(ind.transform, false);
        LineRenderer crackLr = crackObj.AddComponent<LineRenderer>();
        crackLr.positionCount = 5;
        crackLr.loop = false;
        crackLr.useWorldSpace = false;
        crackLr.startWidth = 0.16f;
        crackLr.endWidth = 0.12f;
        crackLr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        crackLr.receiveShadows = false;
        if (sharedSpikeRingMat != null) crackLr.sharedMaterial = sharedSpikeRingMat;
        Color crackCol = new Color(1f, 0.85f, 0.95f, 0.92f);
        crackLr.startColor = crackCol;
        crackLr.endColor = color;
        float rInner = radius * 0.65f;
        crackLr.SetPosition(0, new Vector3(-rInner, 0.01f, -rInner));
        crackLr.SetPosition(1, new Vector3(rInner, 0.01f, rInner));
        crackLr.SetPosition(2, Vector3.up * 0.01f);
        crackLr.SetPosition(3, new Vector3(-rInner, 0.01f, rInner));
        crackLr.SetPosition(4, new Vector3(rInner, 0.01f, -rInner));

        return ind;
    }

    private static void ClearGameObjectList(List<GameObject> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] != null) Destroy(list[i]);
        }
        list.Clear();
    }

    private IEnumerator EruptAndShatterSpikeWave(GameObject prefabUse, Vector3 centerPos, List<Vector3> positions, List<Transform> trackList, float holdTime)
    {
        TriggerCameraShake(0.32f, 0.20f);
        List<Transform> waveSpikes = new List<Transform>(positions.Count);
        List<Vector3> startPositions = new List<Vector3>(positions.Count);

        for (int i = 0; i < positions.Count; i++)
        {
            Vector3 p = positions[i];
            Vector3 startUnder = p + Vector3.down * 3.2f;
            Vector3 outDir = Vector3.ProjectOnPlane(p - centerPos, Vector3.up);
            Quaternion rot = outDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(outDir.normalized) : Quaternion.identity;

            if (prefabUse != null)
            {
                GameObject spikeObj = Instantiate(prefabUse, startUnder, rot);
                waveSpikes.Add(spikeObj.transform);
                trackList.Add(spikeObj.transform);
                startPositions.Add(startUnder);

                SpikeDamageDealer dealer = spikeObj.GetComponent<SpikeDamageDealer>();
                if (dealer == null) dealer = spikeObj.AddComponent<SpikeDamageDealer>();
                dealer.damage = Mathf.Min(wideSpikeDamage, 34);
            }
        }

        float elapsed = 0f;
        const float emergeDuration = 0.11f;
        while (elapsed < emergeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / emergeDuration);
            for (int i = 0; i < waveSpikes.Count; i++)
            {
                if (waveSpikes[i] != null)
                    waveSpikes[i].position = Vector3.Lerp(startPositions[i], positions[i], t);
            }
            yield return null;
        }

        yield return new WaitForSeconds(holdTime);

        TriggerCameraShake(0.16f, 0.08f);
        for (int i = 0; i < waveSpikes.Count; i++)
        {
            if (waveSpikes[i] != null)
            {
                GameObject spikeGo = waveSpikes[i].gameObject;
                trackList.Remove(waveSpikes[i]);
                // Explosão cosmética bonitinha em estilhaços 3D (ZERO dano ao player!)
                StartCoroutine(ShatterSpikeCosmeticallyRoutine(spikeGo));
            }
        }
    }

    /// <summary>
    /// Animação cosmética de estilhaçamento dos cristais no fim do ataque (ZERO dano ao player!):
    /// desliga colisores imediatamente, faz um pulso/tremor rápido de ruptura e explode em 6 cacos 3D girando com brilho!
    /// </summary>
    private IEnumerator ShatterSpikeCosmeticallyRoutine(GameObject spikeObj)
    {
        if (spikeObj == null) yield break;

        // 1. Garante ZERO dano imediatamente durante a animação de explosão
        SpikeDamageDealer[] dealers = spikeObj.GetComponentsInChildren<SpikeDamageDealer>(true);
        for (int i = 0; i < dealers.Length; i++)
        {
            if (dealers[i] != null) dealers[i].enabled = false;
        }
        DisableCollidersInHierarchy(spikeObj);

        Vector3 basePos = spikeObj.transform.position;
        Vector3 baseScale = spikeObj.transform.localScale;
        Vector3 burstCenter = basePos + Vector3.up * 0.85f;

        // 2. Breve tremor + inchaço luminoso (0.12s) sinalizando a ruptura do cristal
        float preElapsed = 0f;
        const float preDur = 0.12f;
        while (preElapsed < preDur && spikeObj != null)
        {
            preElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(preElapsed / preDur);
            float scalePulse = 1f + Mathf.Sin(t * Mathf.PI) * 0.16f;
            spikeObj.transform.localScale = baseScale * scalePulse;
            spikeObj.transform.position = basePos + new Vector3(
                UnityEngine.Random.Range(-0.07f, 0.07f),
                UnityEngine.Random.Range(0f, 0.05f),
                UnityEngine.Random.Range(-0.07f, 0.07f));
            yield return null;
        }

        if (spikeObj != null)
        {
            Destroy(spikeObj);
        }

        // 3. Partículas brilhantes + 6 estilhaços 3D prismáticos voando em arco e sumindo suavemente (sem colisão!)
        SpawnSpikeShatterFX(burstCenter);
        SpawnCosmeticCrystalShards(burstCenter);
    }

    private void SpawnCosmeticCrystalShards(Vector3 origin)
    {
        StartCoroutine(AnimateCrystalShardBurstRoutine(origin));
    }

    private IEnumerator AnimateCrystalShardBurstRoutine(Vector3 origin)
    {
        const int shardCount = 6;
        Transform[] shards = new Transform[shardCount];
        Vector3[] velocities = new Vector3[shardCount];
        Vector3[] rotSpeeds = new Vector3[shardCount];
        Vector3[] initialScales = new Vector3[shardCount];

        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material sharedMat = litShader != null ? new Material(litShader) : null;
        if (sharedMat != null)
        {
            Color shardCol = new Color(0.75f, 0.35f, 1f, 1f);
            if (sharedMat.HasProperty("_BaseColor")) sharedMat.SetColor("_BaseColor", shardCol);
            sharedMat.color = shardCol;
            sharedMat.EnableKeyword("_EMISSION");
            sharedMat.SetColor("_EmissionColor", new Color(0.55f, 0.85f, 1.4f));
        }

        for (int i = 0; i < shardCount; i++)
        {
            GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shard.name = "VFX_CrystalShardDebris";
            Collider c = shard.GetComponent<Collider>();
            if (c != null) Destroy(c);

            float ang = (i * (360f / shardCount) + UnityEngine.Random.Range(-22f, 22f)) * Mathf.Deg2Rad;
            Vector3 outDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));

            shard.transform.position = origin + outDir * UnityEngine.Random.Range(0.10f, 0.32f) + Vector3.up * UnityEngine.Random.Range(-0.2f, 0.35f);
            shard.transform.rotation = UnityEngine.Random.rotation;

            // Formato de lasca de cristal alongada (prisma fino)
            Vector3 sc = new Vector3(
                UnityEngine.Random.Range(0.11f, 0.20f),
                UnityEngine.Random.Range(0.30f, 0.52f),
                UnityEngine.Random.Range(0.11f, 0.20f));
            shard.transform.localScale = sc;
            initialScales[i] = sc;

            Renderer r = shard.GetComponent<Renderer>();
            if (r != null && sharedMat != null)
            {
                r.sharedMaterial = sharedMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            shards[i] = shard.transform;
            velocities[i] = outDir * UnityEngine.Random.Range(3.2f, 6.2f) + Vector3.up * UnityEngine.Random.Range(3.8f, 6.8f);
            rotSpeeds[i] = new Vector3(
                UnityEngine.Random.Range(-420f, 420f),
                UnityEngine.Random.Range(-420f, 420f),
                UnityEngine.Random.Range(-420f, 420f));
        }

        float elapsed = 0f;
        const float burstDur = 0.55f;
        while (elapsed < burstDur)
        {
            float dt = Time.deltaTime;
            elapsed += dt;
            float t = Mathf.Clamp01(elapsed / burstDur);
            float shrink = 1f - (t * t);

            for (int i = 0; i < shardCount; i++)
            {
                if (shards[i] == null) continue;
                velocities[i].y -= 15.5f * dt;
                shards[i].position += velocities[i] * dt;
                shards[i].Rotate(rotSpeeds[i] * dt, Space.Self);
                shards[i].localScale = initialScales[i] * shrink;
            }
            yield return null;
        }

        for (int i = 0; i < shardCount; i++)
        {
            if (shards[i] != null) Destroy(shards[i].gameObject);
        }
        if (sharedMat != null) Destroy(sharedMat);
    }

    /// <summary>
    /// Instancia o efeito de estilhaçamento de cristal no ponto onde cada espinho é destruído.
    /// Utiliza prefabs de VFX do projeto (Hovl Studio / Cartoon FX) ou gera partículas cristalinas refinadas com textura.
    /// </summary>
    private void SpawnSpikeShatterFX(Vector3 position)
    {
        if (spikeShatterVFXPrefab != null)
        {
            GameObject fx = Instantiate(spikeShatterVFXPrefab, position, Quaternion.identity);
            fx.transform.localScale = Vector3.one * 0.45f;
            Destroy(fx, 1.5f);
            return;
        }

        // Sistema procedural de partículas de estilhaços cristalinos refinados
        GameObject shatterObj = new GameObject("VFX_SpikeCrystalShatter");
        shatterObj.transform.position = position;

        ParticleSystem ps = shatterObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 0.35f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4.0f, 9.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f); // Partículas muito menores e sutis
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
        main.gravityModifier = 1.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        // Gradiente Crystalline Shard (tons de cristal e faísca brilhante sem parecer shader magenta sem textura)
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(new Color(0.85f, 0.40f, 1.0f), 0.0f),
                new GradientColorKey(new Color(0.50f, 0.85f, 1.0f), 0.4f),
                new GradientColorKey(new Color(1f, 1f, 1f), 1.0f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(1.0f, 0.0f),
                new GradientAlphaKey(0.80f, 0.5f),
                new GradientAlphaKey(0.0f, 1.0f)
            }
        );
        main.startColor = new ParticleSystem.MinMaxGradient(grad);

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0.0f, (short)10, (short)16) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 0.3f;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        AnimationCurve sizeCurve = new AnimationCurve();
        sizeCurve.AddKey(0f, 1.0f);
        sizeCurve.AddKey(0.5f, 0.7f);
        sizeCurve.AddKey(1f, 0.0f);
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1.0f, sizeCurve);

        ParticleSystemRenderer renderer = shatterObj.GetComponent<ParticleSystemRenderer>();
        if (renderer != null)
        {
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            Material particleMat = null;
#if UNITY_EDITOR
            particleMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Hovl Studio/Magic effects pack/Materials/Flash.mat")
                       ?? UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Hovl Studio/Magic effects pack/Materials/Stone.mat");
#endif
            if (particleMat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit")
                        ?? Shader.Find("Sprites/Default");
                particleMat = new Material(s);
            }
            renderer.material = particleMat;
        }

        ps.Play();
        Destroy(shatterObj, 0.8f);
    }

    // =====================================================
    // 💧 CUSPIDA ÁCIDA (FASE 3)
    // =====================================================

    public void PerformAcidSpit()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(AcidSpitRoutine());
    }

    private IEnumerator AcidSpitRoutine()
    {
        isCastingSpell = true;
        BeginDebugAttackTracking("Fase 3: Cuspe Ácido");
        float frenzyMult = phase3FrenzyActivated ? 0.80f : 1.0f;
        acidSpitTimer = Mathf.Max(4.6f, acidSpitCooldown * 0.68f * frenzyMult);
        List<GameObject> indicators = new List<GameObject>();

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.15f : 1.0f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
        }

        if (playerTransform != null)
        {
            Vector3 lookDir = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
            if (lookDir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(lookDir.normalized);
        }

        // Usa o estado REAL AcidSpit do PHASE3.controller
        if (animator != null)
        {
            animator.ResetTrigger("bossLowAttack");
            animator.ResetTrigger("bossUpAttack");
            animator.ResetTrigger("ThornVolley");
            animator.ResetTrigger("Roar");
            if (CurrentPhase == 3 && animator.HasState(0, Animator.StringToHash("AcidSpit")))
            {
                animator.ResetTrigger("AcidSpit");
                animator.SetTrigger("AcidSpit");
                animator.Play("AcidSpit", 0, 0f);
            }
            else if (!string.IsNullOrEmpty(acidSpitAnimTrigger))
            {
                animator.SetTrigger(acidSpitAnimTrigger);
            }
        }

        // Calcula 3 pontos em leque (ou 5 no Frenesi < 16% HP!) — todos legíveis no chão, com dano direto e refletíveis!
        Vector3 mainTarget = playerTransform != null
            ? PredictGroundTarget(0.34f, 2.4f)
            : ResolveGroundPosition(transform.position + transform.forward * 6.5f, transform.position.y);

        Vector3 toTarget = Vector3.ProjectOnPlane(mainTarget - transform.position, Vector3.up);
        float dist = Mathf.Clamp(toTarget.magnitude, 4.0f, 12.5f);
        Vector3 baseDir = toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, baseDir).normalized;

        List<Vector3> landingTargets = new List<Vector3>
        {
            mainTarget,
            ResolveGroundPosition(transform.position + baseDir * Mathf.Max(3.8f, dist - 0.8f) + side * 2.6f, mainTarget.y),
            ResolveGroundPosition(transform.position + baseDir * Mathf.Max(3.8f, dist - 0.8f) - side * 2.6f, mainTarget.y)
        };
        if (phase3FrenzyActivated)
        {
            landingTargets.Add(ResolveGroundPosition(transform.position + baseDir * Mathf.Min(13.5f, dist + 2.4f) + side * 1.6f, mainTarget.y));
            landingTargets.Add(ResolveGroundPosition(transform.position + baseDir * Mathf.Min(13.5f, dist + 2.4f) - side * 1.6f, mainTarget.y));
        }

        foreach (Vector3 pt in landingTargets)
        {
            indicators.Add(SpawnAcidIndicator(pt));
        }

        try
        {
            float telegraph = Mathf.Clamp(acidSpitTelegraphDuration * (phase3FrenzyActivated ? 0.82f : 1.0f), 0.55f, 0.85f);
            float tElap = 0f;
            while (tElap < telegraph)
            {
                if (IsDead || IsStunned) yield break;
                tElap += Time.deltaTime;
                if (tElap < telegraph * 0.45f) HandleRotationSmooth(turnSmoothSpeed * 1.4f);
                yield return null;
            }

            ClearGameObjectList(indicators);

            if (acidSpitSound != null) PlayAcidSpitSound();
            else if (bossAudio != null) bossAudio.PlayAcidSpit();
            OnAcidSpitTriggered?.Invoke();

            Vector3 spawnPos = (acidSpitLaunchPoint != null)
                ? acidSpitLaunchPoint.position
                : (phase3ProjectileSpawnPoint != null ? phase3ProjectileSpawnPoint.position : transform.position + Vector3.up * 1.9f + transform.forward * 0.9f);

            for (int i = 0; i < landingTargets.Count; i++)
            {
                bool centerSmoke = (i == 0);
                LaunchSingleAcidSpit(
                    spawnPos,
                    landingTargets[i],
                    2.5f + (i % 3) * 0.35f,
                    isMiasmaBomb: false,
                    spawnSmokeOnImpact: centerSmoke,
                    smokeRadius: 2.7f,
                    smokeDuration: 5.5f,
                    spawnPuddle: true,
                    showLandingRing: true,
                    visualScale: centerSmoke ? 1.15f : 0.95f);
            }

            TriggerCameraShake(0.20f, 0.12f);
            if (showDebugLog) Debug.Log($"[BossController] 💧 AcidSpit 2.0 em leque ({landingTargets.Count} globos orgânicos + fumaça central) lançado!");

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("AcidSpit", 1.35f));
        }
        finally
        {
            EndDebugAttackTracking();
            ClearGameObjectList(indicators);
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            SetAttackRecovery(phase3FrenzyActivated ? 1.05f : 1.30f, canChain: true);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private Vector3 GetPhase3MouthSpawnPos(Vector3 fallbackForward)
    {
        if (acidSpitLaunchPoint != null) return acidSpitLaunchPoint.position;
        if (phase3ProjectileSpawnPoint != null) return phase3ProjectileSpawnPoint.position;
        Vector3 fwd = fallbackForward.sqrMagnitude > 0.001f ? fallbackForward.normalized : transform.forward;
        return transform.position + Vector3.up * 2.0f + fwd * 1.0f;
    }

    private void LaunchSingleAcidSpit(
        Vector3 spawnPos,
        Vector3 targetPos,
        float arcHeight,
        bool isMiasmaBomb = false,
        bool spawnSmokeOnImpact = false,
        float smokeRadius = 3.8f,
        float smokeDuration = 8.0f,
        bool spawnPuddle = true,
        bool showLandingRing = false,
        float visualScale = 1.0f)
    {
        GameObject spitObj = null;
        if (acidSpitProjectilePrefab != null)
        {
            spitObj = Instantiate(acidSpitProjectilePrefab, spawnPos, Quaternion.identity);
        }
        else
        {
            spitObj = new GameObject(isMiasmaBomb ? "Boss_MiasmaBomb" : "Boss_AcidSpitGlob");
            spitObj.transform.position = spawnPos;
            spitObj.AddComponent<Rigidbody>();
        }

        if (spitObj != null)
        {
            AcidSpitProjectile proj = spitObj.GetComponent<AcidSpitProjectile>();
            if (proj == null) proj = spitObj.AddComponent<AcidSpitProjectile>();
            proj.owner = gameObject;
            proj.impactDamage = Mathf.Max(16, acidSpitDamage);
            proj.acidPuddlePrefab = acidPuddlePrefabForSpit;
            proj.isMiasmaBomb = isMiasmaBomb;
            proj.spawnSmokeOnImpact = spawnSmokeOnImpact;
            proj.smokeRadius = smokeRadius;
            proj.smokeDuration = smokeDuration;
            proj.spawnPuddleOnImpact = spawnPuddle;
            proj.visualScale = visualScale;
            proj.Launch(targetPos, arcHeight, showLandingRing);

            Collider spitCol = spitObj.GetComponent<Collider>();
            if (spitCol == null) spitCol = spitObj.GetComponentInChildren<Collider>();
            Collider bossRoot = GetComponent<Collider>();
            if (spitCol != null && bossRoot != null)
                Physics.IgnoreCollision(spitCol, bossRoot, true);
        }
    }

    // =====================================================
    // 🧪 VARIAÇÃO DE CUSPE: RAJADA ÁCIDA PERSEGUIDA (3x / 4x NO FRENESI)
    // =====================================================

    public void PerformPhase3AcidBurst()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3AcidBurstRoutine());
    }

    private IEnumerator Phase3AcidBurstRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        BeginDebugAttackTracking("Fase 3: Rajada Ácida 3x");
        float frenzyMult = phase3FrenzyActivated ? 0.80f : 1.0f;
        acidSpitTimer = Mathf.Max(4.8f, acidSpitCooldown * 0.72f * frenzyMult);

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.18f : 1.05f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (CurrentPhase == 3 && animator.HasState(0, Animator.StringToHash("AcidSpit")))
            {
                animator.ResetTrigger("AcidSpit");
                animator.SetTrigger("AcidSpit");
                animator.Play("AcidSpit", 0, 0f);
            }
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            Vector3 lastPlayerPos = playerTransform != null ? playerTransform.position : transform.position + transform.forward * 7f;
            float windup = phase3FrenzyActivated ? 0.42f : 0.52f;
            float e = 0f;
            while (e < windup)
            {
                if (IsDead || IsStunned) yield break;
                e += Time.deltaTime;
                HandleRotationSmooth(turnSmoothSpeed * 1.8f);
                if (playerTransform != null) lastPlayerPos = Vector3.Lerp(lastPlayerPos, playerTransform.position, Time.deltaTime * 6f);
                yield return null;
            }

            int shots = phase3FrenzyActivated ? 4 : 3;
            for (int i = 0; i < shots; i++)
            {
                if (IsDead || IsStunned) yield break;

                Vector3 targetPos;
                if (playerTransform != null)
                {
                    Vector3 curPos = playerTransform.position;
                    Vector3 estVel = (curPos - lastPlayerPos) / Mathf.Max(0.05f, 0.28f);
                    estVel.y = 0f;
                    if (estVel.magnitude > 9f) estVel = estVel.normalized * 9f;
                    lastPlayerPos = curPos;

                    // Prevê ligeiramente para onde o player está correndo!
                    Vector3 predicted = curPos + estVel * (0.28f + i * 0.08f);
                    targetPos = ResolveGroundPosition(predicted, curPos.y);

                    Vector3 look = Vector3.ProjectOnPlane(targetPos - transform.position, Vector3.up);
                    if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
                }
                else
                {
                    targetPos = ResolveGroundPosition(transform.position + transform.forward * (5.5f + i * 1.8f), transform.position.y);
                }

                if (acidSpitSound != null) PlayAcidSpitSound();
                else if (bossAudio != null) bossAudio.PlayAcidSpit();
                OnAcidSpitTriggered?.Invoke();

                Vector3 spawnPos = GetPhase3MouthSpawnPos(transform.forward);
                bool lastShotLeavesSmoke = (i == shots - 1);
                LaunchSingleAcidSpit(
                    spawnPos,
                    targetPos,
                    arcHeight: 2.1f + i * 0.25f,
                    isMiasmaBomb: false,
                    spawnSmokeOnImpact: lastShotLeavesSmoke,
                    smokeRadius: 3.1f,
                    smokeDuration: 6.5f,
                    spawnPuddle: true,
                    showLandingRing: true,
                    visualScale: lastShotLeavesSmoke ? 1.25f : 0.95f);

                TriggerCameraShake(0.14f, 0.09f);
                if (i < shots - 1)
                {
                    yield return new WaitForSeconds(phase3FrenzyActivated ? 0.24f : 0.30f);
                }
            }

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("AcidSpit", 1.25f));
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.00f : 1.25f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 0.95f : 1.20f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    // =====================================================
    // ☁️ NOVO ATAQUE 1: BOMBA DE MIASMA / CORTINA DE FUMAÇA TÓXICA
    // =====================================================

    public void PerformPhase3SmokeBarrage()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3SmokeBarrageRoutine());
    }

    private IEnumerator Phase3SmokeBarrageRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        BeginDebugAttackTracking("Fase 3: Bomba de Miasma");
        phase3SmokeCooldownEndTime = Time.time + (phase3FrenzyActivated ? 8.5f : 11.0f);

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.15f : 1.0f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            string animName = animator.HasState(0, Animator.StringToHash("AcidSpit")) ? "AcidSpit" : "Roar";
            animator.Play(animName, 0, 0f);
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            float windup = phase3FrenzyActivated ? 0.48f : 0.60f;
            float e = 0f;
            while (e < windup)
            {
                if (IsDead || IsStunned) yield break;
                e += Time.deltaTime;
                HandleRotationSmooth(turnSmoothSpeed * 1.5f);
                yield return null;
            }

            Vector3 pPos = playerTransform != null
                ? ResolveGroundPosition(playerTransform.position, playerTransform.position.y)
                : ResolveGroundPosition(transform.position + transform.forward * 7f, transform.position.y);
            Vector3 toPlayer = Vector3.ProjectOnPlane(pPos - transform.position, Vector3.up);
            Vector3 dir = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
            float dist = Mathf.Clamp(toPlayer.magnitude, 4.5f, 12.0f);

            // Cerca as rotas de fuga com nuvens de fumaça tóxica (3 bombas, 4 no Frenesi!)
            List<Vector3> smokeTargets = new List<Vector3>
            {
                ResolveGroundPosition(pPos + side * 2.8f, pPos.y),
                ResolveGroundPosition(pPos - side * 2.8f, pPos.y),
                ResolveGroundPosition(transform.position + dir * Mathf.Max(3.6f, dist * 0.55f), pPos.y)
            };
            if (phase3FrenzyActivated)
            {
                smokeTargets.Add(ResolveGroundPosition(pPos + dir * 2.8f, pPos.y));
            }

            if (acidSpitSound != null) PlayAcidSpitSound();
            else if (bossAudio != null) bossAudio.PlayAcidSpit();

            Vector3 spawnPos = GetPhase3MouthSpawnPos(dir);
            for (int i = 0; i < smokeTargets.Count; i++)
            {
                LaunchSingleAcidSpit(
                    spawnPos,
                    smokeTargets[i],
                    arcHeight: 3.8f + (i % 2) * 0.65f,
                    isMiasmaBomb: true,
                    spawnSmokeOnImpact: true,
                    smokeRadius: 5.0f,
                    smokeDuration: 9.0f,
                    spawnPuddle: false,
                    showLandingRing: true,
                    visualScale: 1.40f);
            }

            TriggerCameraShake(0.24f, 0.15f);
            if (showDebugLog) Debug.Log($"[BossController] ☁️ Fase 3 — Bomba de Miasma ({smokeTargets.Count} cápsulas de smoke tóxica lançadas)!");

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("AcidSpit", 1.35f));
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.05f : 1.30f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.00f : 1.25f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    // =====================================================
    // 🌊 NOVO ATAQUE 2: SOPRO ÁCIDO EM VARREDURA DE CONE (ACID BREATH SWEEP)
    // =====================================================

    public void PerformPhase3AcidBreathSweep()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3AcidBreathSweepRoutine());
    }

    private IEnumerator Phase3AcidBreathSweepRoutine(float orbitSide = 0f)
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        isAttacking = true;
        BeginDebugAttackTracking("Fase 3: Sopro Ácido (Cone)");
        phase3BreathCooldownEndTime = Time.time + (phase3FrenzyActivated ? 7.8f : 10.2f);

        GameObject chargeOrb = null;
        GameObject breathObj = null;

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = 1.45f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("Roar")))
            {
                animator.ResetTrigger("Roar");
                animator.SetTrigger("Roar");
                animator.Play("Roar", 0, 0f);
            }
            else if (animator.HasState(0, Animator.StringToHash("AcidSpit")))
            {
                animator.Play("AcidSpit", 0, 0f);
            }
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            float chargeTime = phase3FrenzyActivated ? 0.55f : 0.68f;

            // Esfera de carregamento brilhando na boca como telegrafia orgânica (material compartilhado!)
            chargeOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            chargeOrb.name = "VFX_AcidBreathCharge";
            Destroy(chargeOrb.GetComponent<Collider>());
            activePhase3TempVfx = chargeOrb;
            Renderer cRend = chargeOrb.GetComponent<Renderer>();
            if (cRend != null)
            {
                cRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (sharedAcidChargeOrbMat == null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                    sharedAcidChargeOrbMat = new Material(sh);
                    Color col = new Color(0.32f, 1f, 0.25f, 0.92f);
                    if (sharedAcidChargeOrbMat.HasProperty("_BaseColor")) sharedAcidChargeOrbMat.SetColor("_BaseColor", col);
                    if (sharedAcidChargeOrbMat.HasProperty("_Color")) sharedAcidChargeOrbMat.SetColor("_Color", col);
                }
                cRend.sharedMaterial = sharedAcidChargeOrbMat;
            }

            if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();

            // Escolhe o lado uma única vez e mostra o início da varredura durante a carga.
            const float halfSweepAngle = 58f;
            float sweepDirSign = orbitSide != 0f ? -orbitSide : (UnityEngine.Random.value < 0.5f ? 1f : -1f);
            Vector3 centerFwd = transform.forward;
            float cElap = 0f;
            while (cElap < chargeTime)
            {
                if (IsDead || IsStunned) yield break;
                cElap += Time.deltaTime;
                if (cElap < chargeTime * 0.65f)
                {
                    HandleRotationSmooth(turnSmoothSpeed * 1.6f);
                    centerFwd = transform.forward;
                }
                else
                {
                    float windup = Mathf.InverseLerp(0.65f, 1f, cElap / chargeTime);
                    transform.rotation = Quaternion.AngleAxis(-halfSweepAngle * sweepDirSign * windup, Vector3.up)
                        * Quaternion.LookRotation(centerFwd, Vector3.up);
                }
                if (chargeOrb != null)
                {
                    chargeOrb.transform.position = GetPhase3MouthSpawnPos(transform.forward);
                    float s = Mathf.Lerp(0.18f, 0.72f, cElap / chargeTime) * (1f + 0.12f * Mathf.Sin(cElap * 40f));
                    chargeOrb.transform.localScale = Vector3.one * s;
                }
                yield return null;
            }

            if (chargeOrb != null) { Destroy(chargeOrb); chargeOrb = null; activePhase3TempVfx = null; }

            // Cria o jato contínuo de spray ácido + fumaça que varre 116° com ALCANCE LONGO (18.5m)!
            centerFwd = Vector3.ProjectOnPlane(centerFwd, Vector3.up);
            if (centerFwd.sqrMagnitude < 0.001f) centerFwd = Vector3.forward;
            centerFwd.Normalize();

            const float sweepRange = 18.5f;
            float sweepDuration = phase3FrenzyActivated ? 1.15f : 1.38f;

            breathObj = CreateAcidBreathJetObject(GetPhase3MouthSpawnPos(transform.forward), transform.rotation, sweepRange);
            activePhase3TempVfx = breathObj;
            if (acidSpitSound != null) PlayAcidSpitSound();
            else if (bossAudio != null) bossAudio.PlayAcidSpit();

            BossPhase3AcidPuddles puddleCtrl = cachedPhase3Puddles != null ? cachedPhase3Puddles : GetComponent<BossPhase3AcidPuddles>();
            bool hitPlayerDuringSweep = false;
            float nextHazardSpawnT = 0.22f;
            float sElap = 0f;

            while (sElap < sweepDuration)
            {
                if (IsDead || IsStunned) yield break;
                sElap += Time.deltaTime;
                float t = Mathf.Clamp01(sElap / sweepDuration);
                float curAngle = Mathf.Lerp(-halfSweepAngle * sweepDirSign, halfSweepAngle * sweepDirSign, t);
                Vector3 jetDir = (Quaternion.Euler(0f, curAngle, 0f) * centerFwd).normalized;

                // Gira levemente o corpo acompanhando o jato para parecer natural
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(jetDir, Vector3.up), Time.deltaTime * 10f);

                if (breathObj != null)
                {
                    breathObj.transform.position = GetPhase3MouthSpawnPos(jetDir);
                    breathObj.transform.rotation = Quaternion.LookRotation(jetDir, Vector3.up);
                }

                // Hitbox progressiva: o alcance cresce acompanhando o deslocamento real das partículas do jato (0 -> 18.5m em 0.42s)!
                float liveReach = Mathf.Lerp(2.5f, sweepRange, Mathf.Clamp01(sElap / 0.42f));
                if (!hitPlayerDuringSweep && playerTransform != null)
                {
                    Vector3 toP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                    float distP = toP.magnitude;
                    float heightDiff = Mathf.Abs(playerTransform.position.y - transform.position.y);
                    if (distP >= 0.8f && distP <= liveReach + 0.25f && heightDiff <= 2.8f)
                    {
                        float angToJet = Vector3.Angle(jetDir, toP.normalized);
                        if (angToJet <= 14.5f)
                        {
                            PlayerHealth ph = playerTransform.GetComponent<PlayerHealth>() ?? playerTransform.GetComponentInParent<PlayerHealth>();
                            if (ph != null)
                            {
                                hitPlayerDuringSweep = true;
                                bool wasInvuln = ph.isInvulnerable;
                                ph.TakeDamage(Mathf.Max(22, acidSpitDamage + 6), gameObject);
                                if (!wasInvuln)
                                {
                                    PoisonedStatus.ApplyPoison(ph.gameObject, 4, 0.20f, 3.5f);
                                    TriggerHeavyPlayerHitFeedback(0.28f, 0.20f, 0.04f);
                                }
                            }
                        }
                    }
                }

                // Deixa poça + nuvem de smoke cobrindo bem a arena à distância (6.5m até 15.5m!)
                if (t >= nextHazardSpawnT)
                {
                    Vector3 hazardPos = ResolveGroundPosition(transform.position + jetDir * UnityEngine.Random.Range(6.5f, 15.5f), transform.position.y);
                    if (puddleCtrl != null) puddleCtrl.SpawnPuddleAt(hazardPos);
                    if (nextHazardSpawnT > 0.42f)
                    {
                        ToxicSmokeZone.Spawn(hazardPos, 3.8f, 7.0f);
                    }
                    nextHazardSpawnT += 0.28f;
                }

                if (Mathf.FloorToInt(sElap * 10f) % 3 == 0) TriggerCameraShake(0.08f, 0.06f);
                yield return null;
            }

            // Encerra emissão de partículas deixando a fumaça dissipar naturalmente
            if (breathObj != null)
            {
                ParticleSystem[] pss = breathObj.GetComponentsInChildren<ParticleSystem>();
                for (int i = 0; i < pss.Length; i++) pss[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
                Destroy(breathObj, 1.4f);
                if (activePhase3TempVfx == breathObj) activePhase3TempVfx = null;
                breathObj = null;
            }

            if (showDebugLog) Debug.Log("[BossController] 🌊 Fase 3 — Sopro Ácido em Varredura (108°) concluído!");
            isRecovering = true;
            yield return new WaitForSeconds(0.32f);
        }
        finally
        {
            if (chargeOrb != null) Destroy(chargeOrb);
            if (breathObj != null) Destroy(breathObj);
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isAttacking = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.15f : 1.40f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.10f : 1.35f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private GameObject CreateAcidBreathJetObject(Vector3 pos, Quaternion rot, float range)
    {
        GameObject root = new GameObject("VFX_AcidBreathSweepJet");
        root.transform.position = pos;
        root.transform.rotation = rot;

        // Camada 1: jato denso de spray/gotas ácidas brilhantes (calibrado p/ alcance longo de 18.5m!)
        ParticleSystem spray = root.AddComponent<ParticleSystem>();
        var sMain = spray.main;
        sMain.loop = true;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.62f, 0.92f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(range * 1.15f, range * 1.55f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
        sMain.gravityModifier = 0.14f;
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        sMain.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.34f, 1f, 0.24f, 0.95f),
            new Color(0.10f, 0.82f, 0.28f, 0.85f));
        sMain.maxParticles = 260;

        var sEm = spray.emission;
        sEm.rateOverTime = 185f;

        var sShape = spray.shape;
        sShape.shapeType = ParticleSystemShapeType.Cone;
        sShape.angle = 11.5f;
        sShape.radius = 0.30f;

        var sSize = spray.sizeOverLifetime;
        sSize.enabled = true;
        sSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.55f, 1.45f), new Keyframe(1f, 0.35f)));

        var sRend = root.GetComponent<ParticleSystemRenderer>();
        sRend.renderMode = ParticleSystemRenderMode.Billboard;
        sRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sRend.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();

        // Camada 2: nuvem de fumaça esmeralda/roxa acompanhando o sopro longo
        GameObject smokeChild = new GameObject("BreathSmoke");
        smokeChild.transform.SetParent(root.transform, false);
        ParticleSystem smoke = smokeChild.AddComponent<ParticleSystem>();
        var kMain = smoke.main;
        kMain.loop = true;
        kMain.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
        kMain.startSpeed = new ParticleSystem.MinMaxCurve(range * 0.85f, range * 1.20f);
        kMain.startSize = new ParticleSystem.MinMaxCurve(1.35f, 2.85f);
        kMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        kMain.simulationSpace = ParticleSystemSimulationSpace.World;
        kMain.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.16f, 0.85f, 0.30f, 0.48f),
            new Color(0.45f, 0.16f, 0.72f, 0.38f));
        kMain.maxParticles = 140;

        var kEm = smoke.emission;
        kEm.rateOverTime = 85f;

        var kShape = smoke.shape;
        kShape.shapeType = ParticleSystemShapeType.Cone;
        kShape.angle = 14.5f;
        kShape.radius = 0.42f;

        var kCol = smoke.colorOverLifetime;
        kCol.enabled = true;
        Gradient kg = new Gradient();
        kg.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0f, 1f) });
        kCol.color = new ParticleSystem.MinMaxGradient(kg);

        var kRend = smokeChild.GetComponent<ParticleSystemRenderer>();
        kRend.renderMode = ParticleSystemRenderMode.Billboard;
        kRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        kRend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();

        spray.Play();
        smoke.Play();
        return root;
    }

    // =====================================================
    // 🌋 NOVO ATAQUE 3: ERUPÇÃO DE GÊISERES TÓXICOS (DETONA POÇAS DA ARENA!)
    // =====================================================

    public void PerformPhase3ToxicGeysers()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3ToxicGeysersRoutine());
    }

    private IEnumerator Phase3ToxicGeysersRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        BeginDebugAttackTracking("Fase 3: Gêiseres Tóxicos");
        phase3GeyserCooldownEndTime = Time.time + (phase3FrenzyActivated ? 8.5f : 11.5f);

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.22f : 1.12f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("SpellUppercut")))
            {
                animator.ResetTrigger("SpellUppercut");
                animator.SetTrigger("SpellUppercut");
                animator.Play("SpellUppercut", 0, 0f);
            }
            else if (animator.HasState(0, Animator.StringToHash("Roar")))
            {
                animator.ResetTrigger("Roar");
                animator.SetTrigger("Roar");
                animator.Play("Roar", 0, 0f);
            }
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();
            Vector3 bossGround = ResolveGroundPosition(transform.position, transform.position.y);
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(
                bossGround + Vector3.up * 0.10f,
                14.0f,
                new Color(0.26f, 1f, 0.36f, 0.80f),
                new Color(0.55f, 0.18f, 0.90f, 0f),
                0.55f,
                0.85f);
            TriggerCameraShake(0.28f, 0.18f);

            float telegraph = phase3FrenzyActivated ? 0.68f : 0.80f;
            int geyserDmg = Mathf.Max(24, acidSpitDamage + 6);
            int eruptedCount = 0;

            // 1. Detona até 5 poças ácidas vivas na arena em Gêiseres + Smoke!
            List<AcidPuddle> livePuddles = AcidPuddle.GetActivePuddlesSnapshot();
            for (int i = 0; i < livePuddles.Count && eruptedCount < 5; i++)
            {
                AcidPuddle p = livePuddles[i];
                if (p != null && p.CanEruptAsGeyser)
                {
                    p.TriggerGeyserEruption(telegraph, 2.75f, geyserDmg, leaveSmoke: (eruptedCount % 2 == 0), bossOwner: gameObject);
                    eruptedCount++;
                }
            }

            // 2. Se houver menos de 3 poças na arena, cria gêiseres extras próximos ao player para o ataque nunca sair vazio!
            int extraNeeded = Mathf.Max(phase3FrenzyActivated ? 2 : 1, 3 - eruptedCount);
            Vector3 pCenter = playerTransform != null
                ? ResolveGroundPosition(playerTransform.position, playerTransform.position.y)
                : ResolveGroundPosition(transform.position + transform.forward * 6.5f, transform.position.y);

            for (int k = 0; k < extraNeeded; k++)
            {
                Vector3 offset = (k == 0)
                    ? Vector3.zero
                    : new Vector3(Mathf.Cos(k * 2.1f) * 3.4f, 0f, Mathf.Sin(k * 2.1f) * 3.4f);
                Vector3 gPos = ResolveGroundPosition(pCenter + offset, pCenter.y);
                StartCoroutine(StandaloneToxicGeyserRoutine(gPos, telegraph + k * 0.14f, 2.75f, geyserDmg, leaveSmoke: true));
            }

            if (showDebugLog) Debug.Log($"[BossController] 🌋 Fase 3 — Erupção de Gêiseres ({eruptedCount} poças detonadas + {extraNeeded} gêiseres extras)!");

            yield return new WaitForSeconds(telegraph + 0.35f);
            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("SpellUppercut", 1.50f));
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.10f : 1.35f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.05f : 1.30f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private IEnumerator StandaloneToxicGeyserRoutine(Vector3 groundPos, float telegraphTime, float radius, int dmg, bool leaveSmoke)
    {
        GameObject ringGo = new GameObject("StandaloneGeyserWarning");
        ringGo.transform.position = groundPos + Vector3.up * 0.08f;
        LineRenderer lr = ringGo.AddComponent<LineRenderer>();
        const int segs = 28;
        lr.positionCount = segs;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Material sharedGeyserLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedGeyserLineMat != null) lr.sharedMaterial = sharedGeyserLineMat;

        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }

        float e = 0f;
        while (e < telegraphTime)
        {
            if (IsDead) { Destroy(ringGo); yield break; }
            e += Time.deltaTime;
            float t = Mathf.Clamp01(e / Mathf.Max(0.1f, telegraphTime));
            Color c = Color.Lerp(new Color(0.24f, 1f, 0.36f, 0.85f), new Color(1f, 0.92f, 0.25f, 1f), t);
            lr.startColor = c;
            lr.endColor = c;
            lr.startWidth = Mathf.Lerp(0.14f, 0.30f, t);
            lr.endWidth = lr.startWidth;
            yield return null;
        }

        Destroy(ringGo);
        if (IsDead) yield break;

        AcidPuddle.SpawnToxicGeyserColumnVFX(groundPos, radius);
        TriggerCameraShake(0.20f, 0.14f);

        Collider[] hits = Physics.OverlapSphere(groundPos + Vector3.up * 1.4f, radius);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i];
            if (c == null) continue;
            PlayerHealth ph = c.GetComponent<PlayerHealth>() ?? c.GetComponentInParent<PlayerHealth>();
            if (ph != null)
            {
                float planar = Vector3.Distance(
                    new Vector3(ph.transform.position.x, 0f, ph.transform.position.z),
                    new Vector3(groundPos.x, 0f, groundPos.z));
                if (planar <= radius + 0.25f)
                {
                    ph.TakeDamage(dmg, gameObject);
                    PoisonedStatus.ApplyPoison(ph.gameObject, 3, 0.18f, 3.0f);
                }
                break;
            }
        }

        if (leaveSmoke)
        {
            ToxicSmokeZone.Spawn(groundPos, Mathf.Clamp(radius * 1.15f, 2.8f, 4.2f), 6.5f);
        }
    }

    // =====================================================
    // 🌧️ NOVO ATAQUE 4: CHUVA DE ESPOROS DA FLORESTA (SPORE MORTAR RAIN)
    // =====================================================

    public void PerformPhase3SporeRain()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3SporeRainRoutine());
    }

    private IEnumerator Phase3SporeRainRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        BeginDebugAttackTracking("Fase 3: Chuva de Esporos");
        phase3SporeRainCooldownEndTime = Time.time + (phase3FrenzyActivated ? 9.0f : 12.0f);

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.15f : 1.0f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("Roar")))
            {
                animator.ResetTrigger("Roar");
                animator.SetTrigger("Roar");
                animator.Play("Roar", 0, 0f);
            }
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();
            Vector3 crownPos = transform.position + Vector3.up * 2.8f;
            VFXManager.Play(VFXType.CocoonLeavesBurst, crownPos, Quaternion.identity);
            TriggerCameraShake(0.24f, 0.15f);

            yield return new WaitForSeconds(0.45f);
            if (IsDead || IsStunned) yield break;

            int count = phase3FrenzyActivated ? 7 : 5;
            for (int i = 0; i < count; i++)
            {
                if (IsDead || IsStunned) yield break;

                Vector3 basePos = playerTransform != null
                    ? playerTransform.position
                    : (transform.position + transform.forward * 7.5f);
                Vector2 jitter = UnityEngine.Random.insideUnitCircle * (i == 0 ? 0.5f : 2.6f);
                Vector3 dropTarget = ResolveGroundPosition(basePos + new Vector3(jitter.x, 0f, jitter.y), basePos.y);

                bool makeSmoke = (i % 2 == 1);
                if (acidSpitSound != null && i % 2 == 0) PlayAcidSpitSound();

                LaunchSingleAcidSpit(
                    crownPos + new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), 0f, UnityEngine.Random.Range(-0.5f, 0.5f)),
                    dropTarget,
                    arcHeight: 6.2f + (i % 3) * 0.7f,
                    isMiasmaBomb: makeSmoke,
                    spawnSmokeOnImpact: makeSmoke,
                    smokeRadius: 3.1f,
                    smokeDuration: 6.5f,
                    spawnPuddle: !makeSmoke,
                    showLandingRing: true,
                    visualScale: makeSmoke ? 1.05f : 0.92f);

                yield return new WaitForSeconds(phase3FrenzyActivated ? 0.24f : 0.30f);
            }

            if (showDebugLog) Debug.Log($"[BossController] 🌧️ Fase 3 — Chuva de Esporos ({count} morteiros alternando ácido e smoke)!");
            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("Roar", 1.25f));
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.10f : 1.35f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.05f : 1.30f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    // =====================================================
    // 🕳️ NOVO ATAQUE 5: SUBMERGIR NA TERRA (CROUCHING INTERROMPÍVEL -> TERRA -> JUMPING!)
    // =====================================================

    public void PerformPhase3BurrowAmbush()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3BurrowAmbushRoutine());
    }

    private IEnumerator Phase3BurrowAmbushRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        isAttacking = true;
        phase3IsChannelingBurrow = true;
        phase3BurrowDamageTaken = 0;
        phase3BurrowWasInterrupted = false;
        phase3BurrowCooldownEndTime = Time.time + (phase3FrenzyActivated ? 13.0f : 16.5f);
        BeginDebugAttackTracking("Fase 3: Burrow (Crouch -> Jump)");

        Transform visRoot = (visualPhase3 != null && visualPhase3.activeInHierarchy) ? visualPhase3.transform : null;
        Vector3 savedVisLocalPos = visRoot != null ? visRoot.localPosition : Vector3.zero;
        bool hidVisuals = false;
        GameObject channelVfx = null;
        GameObject emergeRing = null;

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            // Crouching.anim tem 4.07s e o estado tem Speed 1.35 -> em 0.85x fica ~3.5s, chegando fundo no agachamento sem levantar!
            animator.speed = 0.85f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("Crouching")))
            {
                animator.ResetTrigger("Crouching");
                animator.SetTrigger("Crouching");
                animator.Play("Crouching", 0, 0f);
            }
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            Vector3 startGround = ResolveGroundPosition(transform.position, transform.position.y);

            // 1. CANALIZAÇÃO DE CROUCHING (~1.65s) — Player pode bater bastante (>=110 dano) para INTERROMPER e punir!
            channelVfx = CreateBurrowChannelRingVFX(startGround);
            SpawnPhase3CombatCallout("SUBMERGINDO! (INTERROMPA!)", new Color(0.95f, 0.85f, 0.25f));
            if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();

            float channelDur = phase3FrenzyActivated ? 1.45f : 1.65f;
            float cElap = 0f;
            while (cElap < channelDur)
            {
                if (IsDead || IsStunned) yield break;
                if (phase3BurrowWasInterrupted)
                {
                    phase3IsChannelingBurrow = false;
                    if (channelVfx != null) { Destroy(channelVfx); channelVfx = null; }
                    SpawnPhase3CombatCallout("CANALIZAÇÃO QUEBRADA!", new Color(1f, 0.35f, 0.20f));
                    VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.5f, Quaternion.identity);
                    VFXManager.Play(VFXType.ImpactEyeCandy, transform.position + Vector3.up * 1.5f, Quaternion.identity);
                    TriggerCameraShake(0.35f, 0.22f);
                    TriggerPoiseBreak(2.4f);
                    yield break;
                }
                cElap += Time.deltaTime;
                yield return null;
            }

            // 2. DESCIDA LENTA PARA DENTRO DA TERRA — MANTÉM AGACHADO (NUNCA LEVANTA!)
            // Libera o ancoramento de pés do LateUpdate para o Boss poder afundar (-3.6m) e saltar alto (+3.9m) de verdade!
            // Desativa imediatamente o X-Ray antes de entrar abaixo do piso para o player não ver a silhueta enterrada!
            phase3IsChannelingBurrow = false;
            phase3SuppressXRay = true;
            suppressFootGroundAnchor = true;
            if (animator != null) animator.speed = 0.12f;
            if (health != null) health.isInvulnerable = true;

            VFXManager.Play(VFXType.CocoonLeavesBurst, startGround + Vector3.up * 0.4f, Quaternion.identity);
            TriggerCameraShake(0.20f, 0.14f);

            const float slowSinkDur = 1.15f;
            float sElap = 0f;
            while (sElap < slowSinkDur)
            {
                if (IsDead) yield break;
                sElap += Time.deltaTime;
                float t = Mathf.Clamp01(sElap / slowSinkDur);
                float smoothT = t * t * (3f - 2f * t);
                if (visRoot != null)
                    visRoot.localPosition = savedVisLocalPos + Vector3.down * (3.6f * smoothT);
                yield return null;
            }

            if (channelVfx != null) { Destroy(channelVfx); channelVfx = null; }
            SetPhase3VisualRenderersEnabled(false);
            hidVisuals = true;
            phase3VisualsHiddenForBurrow = true;

            // 3. DESAPARECIMENTO SURPRESA MAIS LONGO (2.4s - 2.9s) — RASTRO SUPER DISCRETO (APENAS POEIRINHA SUTIL!)
            Vector3 burrowPos = startGround;
            float hiddenDur = phase3FrenzyActivated ? 2.25f : UnityEngine.Random.Range(2.45f, 2.95f);
            float tElap = 0f;
            float nextSubtleHintTime = 0.65f;
            while (tElap < hiddenDur)
            {
                if (IsDead) yield break;
                tElap += Time.deltaTime;
                if (playerTransform != null)
                {
                    Vector3 targetP = ResolveGroundPosition(playerTransform.position, startGround.y);
                    burrowPos = Vector3.MoveTowards(burrowPos, targetP, 8.5f * Time.deltaTime);
                }
                // Apenas 2-3 poeirinhas sutis e breves (sem entregar a posição exata!) para manter tensão de ataque surpresa
                if (tElap >= nextSubtleHintTime && tElap < hiddenDur - 0.5f)
                {
                    nextSubtleHintTime += 0.78f;
                    Vector2 jitter = UnityEngine.Random.insideUnitCircle * 1.6f;
                    SpawnSubtleBurrowDustPuff(burrowPos + new Vector3(jitter.x, 0.08f, jitter.y));
                    TriggerCameraShake(0.05f, 0.05f);
                }
                yield return null;
            }

            // Escolhe ponto surpresa perto do player no NavMesh (1.4m - 3.0m)
            Vector3 pNow = playerTransform != null ? playerTransform.position : transform.position;
            Vector3 emergePos = pNow;
            float randAng = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
            float randDist = UnityEngine.Random.Range(1.4f, 3.0f);
            Vector3 candidate = pNow + new Vector3(Mathf.Cos(randAng) * randDist, 0f, Mathf.Sin(randAng) * randDist);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 5.5f, NavMesh.AllAreas))
                emergePos = navHit.position;
            emergePos = ResolveGroundPosition(emergePos, startGround.y);

            // Aviso rápido e justo de fissura no chão (0.58s pulsando) — player NÃO pode ficar em cima de onde ele vai sair!
            const float emergeRadius = 5.0f;
            emergeRing = CreateGroundCircleTelegraph(emergePos, emergeRadius, new Color(0.32f, 1f, 0.35f, 0.95f));
            LineRenderer emergeRingLr = emergeRing != null ? emergeRing.GetComponent<LineRenderer>() : null;
            SpawnSubtleBurrowDustPuff(emergePos + Vector3.up * 0.1f);
            TriggerCameraShake(0.18f, 0.14f);

            const float emergeWarnDur = 0.58f;
            float ewElap = 0f;
            while (ewElap < emergeWarnDur)
            {
                if (IsDead) yield break;
                ewElap += Time.deltaTime;
                if (emergeRingLr != null)
                {
                    float pulse = (Mathf.Sin(ewElap * 36f) + 1f) * 0.5f;
                    Color wc = Color.Lerp(new Color(0.32f, 1f, 0.35f, 0.95f), new Color(1f, 0.92f, 0.25f, 1f), pulse);
                    emergeRingLr.startColor = wc;
                    emergeRingLr.endColor = wc;
                }
                yield return null;
            }

            ClearActiveMeleeTelegraph();
            if (emergeRing != null) { Destroy(emergeRing); emergeRing = null; }

            // 4. ERUPÇÃO EXPLOSIVA + PULSO DE DISTORÇÃO NO AMBIENTE + SALTO ALTO REAL (JUMPING.ANIM)!
            if (agent != null && agent.enabled) agent.Warp(emergePos);
            else transform.position = emergePos;

            if (playerTransform != null)
            {
                Vector3 lookP = Vector3.ProjectOnPlane(playerTransform.position - emergePos, Vector3.up);
                if (lookP.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(lookP.normalized, Vector3.up);
            }

            // Começa abaixo do piso (-2.2m) e dispara para o alto (+3.9m no ar!) enquanto roda Jumping.anim!
            if (visRoot != null) visRoot.localPosition = savedVisLocalPos + Vector3.down * 2.2f;
            SetPhase3VisualRenderersEnabled(true);
            hidVisuals = false;
            phase3VisualsHiddenForBurrow = false;
            if (health != null) health.isInvulnerable = false;

            if (animator != null)
            {
                animator.speed = 1.15f;
                if (animator.HasState(0, Animator.StringToHash("Jumping")))
                {
                    animator.ResetTrigger("Jumping");
                    animator.SetTrigger("Jumping");
                    // Começa em 0.22 (exatamente na impulsão para o alto do Jumping.anim!)
                    animator.Play("Jumping", 0, 0.22f);
                }
            }

            PlayJumpSound();
            // Pulso 3D de distorção que deforma o ambiente em volta + empurrão imediato para o player não poder ficar ali!
            StartCoroutine(SpawnEnvironmentDistortionPulseRoutine(emergePos + Vector3.up * 1.1f, maxRadius: 9.5f, duration: 0.55f));
            VFXManager.Play(VFXType.BossJumpShockwave, emergePos + Vector3.up * 0.15f, Quaternion.identity, 1.35f);
            VFXManager.Play(VFXType.CocoonLeavesBurst, emergePos + Vector3.up * 1.2f, Quaternion.identity);
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(emergePos + Vector3.up * 0.10f, emergeRadius, new Color(0.32f, 1f, 0.42f, 0.96f), new Color(0.08f, 0.48f, 0.14f, 0f), 0.36f, 0.95f);
            ShowDebugHitboxWindow(emergePos, transform.forward, emergeRadius, 360f, 0.30f, BossMeleeHitboxShape.Circle);
            AplicarDanoEKnockbackEmArea(emergePos, emergeRadius, 26, 22.0f, 0.24f);
            TriggerCameraShake(0.45f, 0.30f);

            // Arco parabólico real de salto: emerge de -2.2m -> sobe até +3.9m NO AR -> cai esmagando o chão em 0.0m!
            const float leapDuration = 0.92f;
            const float peakHeight = 3.9f;
            const float landRadius = 5.4f;
            bool landingWarnShown = false;
            float lElap = 0f;
            while (lElap < leapDuration)
            {
                if (IsDead) yield break;
                lElap += Time.deltaTime;
                float lt = Mathf.Clamp01(lElap / leapDuration);
                float heightY;
                if (lt < 0.20f)
                {
                    // Disparo explosivo saindo de baixo da terra até +1.6m
                    float u = lt / 0.20f;
                    heightY = Mathf.Lerp(-2.2f, 1.6f, 1f - Mathf.Pow(1f - u, 2f));
                }
                else
                {
                    // Parábola aérea real: +1.6m -> ápice +3.9m -> aterrissagem pesada em 0.0m!
                    float u = (lt - 0.20f) / 0.80f;
                    float arc = Mathf.Sin(u * Mathf.PI);
                    heightY = Mathf.Lerp(1.6f, 0.0f, u) + arc * (peakHeight - 0.8f);
                }

                // Mostra aviso de pouso nos últimos 0.36s da queda para permitir Esquiva Perfeita limpa!
                if (!landingWarnShown && lt >= 0.60f)
                {
                    landingWarnShown = true;
                    emergeRing = CreateGroundCircleTelegraph(emergePos, landRadius, new Color(0.95f, 0.88f, 0.25f, 0.90f));
                }

                if (visRoot != null)
                    visRoot.localPosition = savedVisLocalPos + Vector3.up * heightY;

                // Só reativa o X-Ray depois que o Boss saiu completamente de baixo da terra!
                if (phase3SuppressXRay && heightY >= 0.15f)
                {
                    phase3SuppressXRay = false;
                }

                yield return null;
            }
            if (visRoot != null) visRoot.localPosition = savedVisLocalPos;
            phase3SuppressXRay = false;
            suppressFootGroundAnchor = false;
            ClearActiveMeleeTelegraph();
            if (emergeRing != null) { Destroy(emergeRing); emergeRing = null; }

            // 5. IMPACTO PESADO NA ATERRISSAGEM DO SALTO!
            PlayStompSound();
            StartCoroutine(SpawnEnvironmentDistortionPulseRoutine(emergePos + Vector3.up * 0.5f, maxRadius: 8.0f, duration: 0.42f));
            VFXManager.Play(VFXType.BossStompShockwave, emergePos + Vector3.up * 0.12f, Quaternion.identity, 1.45f);
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(emergePos + Vector3.up * 0.10f, landRadius, new Color(0.28f, 1f, 0.35f, 0.96f), new Color(0.08f, 0.45f, 0.12f, 0f), 0.34f, 0.85f);
            ShowDebugHitboxWindow(emergePos, transform.forward, landRadius, 360f, 0.26f, BossMeleeHitboxShape.Circle);
            AplicarDanoEKnockbackEmArea(emergePos, landRadius, 22, 18.0f, 0.22f);
            TriggerCameraShake(0.42f, 0.26f);

            BossPhase3AcidPuddles puddleCtrl = cachedPhase3Puddles != null ? cachedPhase3Puddles : GetComponent<BossPhase3AcidPuddles>();
            if (puddleCtrl != null) puddleCtrl.SpawnPuddleAt(emergePos);

            if (showDebugLog) Debug.Log($"[BossController] 🕳️ Fase 3 — Burrow Surpresa (Crouching lento -> Salto +3.9m + Pulso de Distorção) em {emergePos}!");

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("Jumping", 0.95f));
        }
        finally
        {
            phase3IsChannelingBurrow = false;
            phase3SuppressXRay = false;
            suppressFootGroundAnchor = false;
            if (channelVfx != null) Destroy(channelVfx);
            if (emergeRing != null) Destroy(emergeRing);
            ClearActiveMeleeTelegraph();
            if (visRoot != null) visRoot.localPosition = savedVisLocalPos;
            if (hidVisuals || phase3VisualsHiddenForBurrow)
            {
                SetPhase3VisualRenderersEnabled(true);
                phase3VisualsHiddenForBurrow = false;
            }
            if (health != null && !IsDead && !isInvulnerableDuringTransition) health.isInvulnerable = false;

            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isAttacking = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.15f : 1.45f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.05f : 1.35f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private void SpawnSubtleBurrowDustPuff(Vector3 pos)
    {
        GameObject go = new GameObject("VFX_SubtleBurrowPuff");
        go.transform.position = pos;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = false;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.45f, 0.34f, 0.20f, 0.42f), new Color(0.25f, 0.45f, 0.22f, 0.30f));
        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 7) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 32f;
        shape.radius = 0.45f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();
        ps.Play();
        Destroy(go, 1.2f);
    }

    /// <summary>
    /// Cria uma cúpula de onda de choque 3D com shader Custom/ShockwaveDistortion_URP que refrata/deforma
    /// o ambiente em volta do Boss durante a erupção do Burrow!
    /// </summary>
    private IEnumerator SpawnEnvironmentDistortionPulseRoutine(Vector3 center, float maxRadius, float duration)
    {
        GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dome.name = "VFX_EnvironmentDistortionPulse";
        Destroy(dome.GetComponent<Collider>());
        dome.transform.position = center;
        dome.transform.localScale = Vector3.one * 0.5f;

        Renderer rend = dome.GetComponent<Renderer>();
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;

        if (!searchedDistortionShader || cachedDistortionShader == null)
        {
            searchedDistortionShader = true;
            cachedDistortionShader = Shader.Find("Custom/ShockwaveDistortion_URP");
        }
        Shader sh = cachedDistortionShader;
        Material mat = null;
        if (sh != null)
        {
            mat = new Material(sh);
            mat.SetFloat("_DistortionStrength", 0.095f);
            mat.SetFloat("_ChromaticOffset", 0.014f);
            mat.SetColor("_RimColor", new Color(0.45f, 1.65f, 0.58f, 1f));
            mat.SetFloat("_Fade", 1f);
            rend.sharedMaterial = mat;
        }
        else
        {
            Shader fb = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            mat = new Material(fb);
            Color c = new Color(0.35f, 1f, 0.45f, 0.35f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            rend.sharedMaterial = mat;
        }

        float e = 0f;
        while (e < duration && dome != null)
        {
            e += Time.deltaTime;
            float t = Mathf.Clamp01(e / Mathf.Max(0.05f, duration));
            float ease = 1f - Mathf.Pow(1f - t, 2.6f);
            float diameter = Mathf.Lerp(1.2f, maxRadius * 2f, ease);
            dome.transform.localScale = new Vector3(diameter, diameter * 0.72f, diameter);
            if (mat != null && mat.HasProperty("_Fade"))
            {
                mat.SetFloat("_Fade", 1f - t * t);
            }
            yield return null;
        }

        if (dome != null) Destroy(dome);
        if (mat != null) Destroy(mat);
    }

    private void SetPhase3VisualRenderersEnabled(bool visible)
    {
        Transform root = (visualPhase3 != null) ? visualPhase3.transform : transform;
        Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] == null || rends[i] is ParticleSystemRenderer || rends[i] is TrailRenderer) continue;
            // Nunca sobrescreve os overlays de X-Ray gerenciados pelo XRaySilhouetteManager!
            if (rends[i].gameObject.name.EndsWith("_XRaySilhouette")) continue;
            rends[i].enabled = visible;
        }
    }

    private GameObject CreateBurrowChannelRingVFX(Vector3 groundPos)
    {
        GameObject go = new GameObject("VFX_BurrowChannel");
        go.transform.position = groundPos + Vector3.up * 0.15f;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.38f, 0.18f, 0.75f), new Color(0.24f, 0.92f, 0.34f, 0.65f));
        var em = ps.emission;
        em.rateOverTime = 34f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 2.4f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.orbitalY = new ParticleSystem.MinMaxCurve(2.5f);
        vel.y = new ParticleSystem.MinMaxCurve(1.4f);
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();
        ps.Play();
        return go;
    }

    private GameObject CreateUndergroundTrailVFX(Vector3 groundPos)
    {
        GameObject go = new GameObject("VFX_BurrowUndergroundTrail");
        go.transform.position = groundPos + Vector3.up * 0.12f;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.25f);
        main.gravityModifier = 0.85f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.48f, 0.32f, 0.16f, 0.85f), new Color(0.22f, 0.95f, 0.32f, 0.72f));
        var em = ps.emission;
        em.rateOverTime = 48f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.9f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.material = ToxicSmokeZone.GetSharedSmokeParticleMaterial();
        ps.Play();
        return go;
    }

    // =====================================================
    // ⚡ NOVO ATAQUE 6: RAIO DE ESSÊNCIA PLANETÁRIA (KAMEHAMEHA AMARELO — SPELLDEMORADO — RARO!)
    // =====================================================

    public void PerformPhase3EssenceBeam()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3EssenceBeamRoutine());
    }

    private IEnumerator Phase3EssenceBeamRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        isAttacking = true;
        phase3EssenceBeamCooldownEndTime = Time.time + (phase3FrenzyActivated ? 20.0f : 26.0f);
        BeginDebugAttackTracking("Fase 3: RAIO DE ESSÊNCIA (RARO!)");

        EssenceKamehamehaVFX beamVfx = null;

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }

        if (animator != null)
        {
            animator.speed = 1.22f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("SpellDemorado")))
            {
                animator.ResetTrigger("SpellDemorado");
                animator.SetTrigger("SpellDemorado");
                animator.Play("SpellDemorado", 0, 0f);
            }
        }

        BossArmStretch armStretch = GetComponent<BossArmStretch>() ?? GetComponentInChildren<BossArmStretch>();

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            PlayPowerUpSound();
            SpawnPhase3CombatCallout("ESSÊNCIA PLANETÁRIA!", new Color(1f, 0.92f, 0.22f));

            // 1. CONCENTRAÇÃO DE ENERGIA AMARELA NAS MÃOS (2.45s — esfera solar + 3 anéis orbitais + arcos elétricos + vórtice!)
            Vector3 bossGround = ResolveGroundPosition(transform.position, transform.position.y);
            GameObject vfxHost = new GameObject("Boss_EssenceKamehamehaVFX");
            beamVfx = vfxHost.AddComponent<EssenceKamehamehaVFX>();
            activeEssenceBeamVfx = beamVfx;
            beamVfx.BeginCharge(GetPhase3HandsMidpoint(armStretch), bossGround);

            const float chargeDuration = 2.45f;
            const float trackCutoff = 1.85f;
            const float beamLength = 95.0f;
            const float beamWidth = 3.4f;

            Vector3 lockedDir = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (lockedDir.sqrMagnitude < 0.01f) lockedDir = Vector3.forward;

            bool corridorShown = false;
            float cElap = 0f;
            while (cElap < chargeDuration)
            {
                if (IsDead || IsStunned) yield break;
                cElap += Time.deltaTime;
                float t = Mathf.Clamp01(cElap / chargeDuration);

                if (cElap < trackCutoff)
                {
                    HandleRotationSmooth(turnSmoothSpeed * 1.4f);
                    lockedDir = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    if (lockedDir.sqrMagnitude < 0.01f) lockedDir = Vector3.forward;
                }
                else
                {
                    if (!corridorShown)
                    {
                        corridorShown = true;
                        Vector3 gOrigin = ResolveGroundPosition(transform.position, transform.position.y);
                        beamVfx.ShowLockedDangerCorridor(gOrigin, lockedDir, beamLength, beamWidth);
                    }
                    float lockProg = Mathf.Clamp01((cElap - trackCutoff) / Mathf.Max(0.1f, chargeDuration - trackCutoff));
                    beamVfx.UpdateDangerCorridorPulse(lockProg);
                }

                beamVfx.UpdateCharge(GetPhase3HandsMidpoint(armStretch), bossGround, t);

                if (t > 0.45f && Mathf.FloorToInt(cElap * 12f) % 2 == 0)
                    TriggerCameraShake(0.08f * t, 0.06f);

                yield return null;
            }

            // 2. DISPARO MASSIVO DO KAMEHAMEHA AMARELO! (1.95s — 3 tubos plasma + dupla hélice + anéis de choque + impacto na parede!)
            Vector3 fireOrigin = GetPhase3HandsMidpoint(armStretch);
            beamVfx.BeginFire(fireOrigin, lockedDir, beamLength, beamWidth);
            VFXManager.Play(VFXType.ImpactFrame, fireOrigin, Quaternion.identity);
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(
                bossGround + Vector3.up * 0.14f,
                7.5f,
                new Color(1f, 0.94f, 0.25f, 0.92f),
                new Color(1f, 0.65f, 0.05f, 0f),
                0.38f,
                0.85f);
            PlaySuperAttack360Sound();
            TriggerCameraShake(0.55f, 0.35f);

            float fireDuration = 1.95f;
            float fElap = 0f;
            float nextHitAllowedTime = 0f;
            Vector3 beamRight = Vector3.Cross(Vector3.up, lockedDir).normalized;

            while (fElap < fireDuration)
            {
                if (IsDead || IsStunned) yield break;
                fElap += Time.deltaTime;
                float ft = Mathf.Clamp01(fElap / fireDuration);

                Vector3 liveOrigin = GetPhase3HandsMidpoint(armStretch);
                beamVfx.UpdateFire(liveOrigin, lockedDir, ft);
                float liveLen = beamVfx.CurrentActualLength;

                // Hitbox retangular contínua sincronizada com o comprimento real até o fim do mapa — atravessável com Perfect Dash!
                if (ft < 0.88f && Time.time >= nextHitAllowedTime && playerTransform != null)
                {
                    Vector3 flatToP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                    float fwdDist = Vector3.Dot(flatToP, lockedDir);
                    float sideDist = Mathf.Abs(Vector3.Dot(flatToP, beamRight));
                    float heightDiff = Mathf.Abs(playerTransform.position.y - transform.position.y);
                    if (fwdDist >= 0.4f && fwdDist <= liveLen + 0.35f && sideDist <= (beamWidth * 0.5f + 0.15f) && heightDiff <= 3.0f)
                    {
                        PlayerHealth ph = playerTransform.GetComponent<PlayerHealth>() ?? playerTransform.GetComponentInParent<PlayerHealth>();
                        if (ph != null)
                        {
                            nextHitAllowedTime = Time.time + 0.55f;
                            bool wasInvuln = ph.isInvulnerable;
                            ph.TakeDamage(36, gameObject);
                            if (!wasInvuln)
                            {
                                PlayerM pm = ph.GetComponent<PlayerM>() ?? ph.GetComponentInParent<PlayerM>();
                                if (pm != null)
                                {
                                    Vector3 push = (lockedDir * 0.65f + beamRight * (Vector3.Dot(flatToP, beamRight) >= 0f ? 0.75f : -0.75f)).normalized;
                                    pm.ApplyExternalKnockback(push * 24f, 0.28f);
                                }
                                TriggerHeavyPlayerHitFeedback(0.38f, 0.28f, 0.045f);
                            }
                        }
                    }
                }

                if (Mathf.FloorToInt(fElap * 14f) % 2 == 0)
                    TriggerCameraShake(0.22f, 0.12f);

                yield return null;
            }

            beamVfx.StopAndDissipate();
            if (activeEssenceBeamVfx == beamVfx) activeEssenceBeamVfx = null;
            beamVfx = null;

            if (showDebugLog) Debug.Log("[BossController] ⚡ Fase 3 — Raio de Essência Planetária 2.0 (Kamehameha Amarelo) concluído!");

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("SpellDemorado", 2.0f));
        }
        finally
        {
            if (beamVfx != null)
            {
                beamVfx.StopAndDissipate();
                if (activeEssenceBeamVfx == beamVfx) activeEssenceBeamVfx = null;
            }
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isAttacking = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + 1.80f;
            meleeTimer = Mathf.Max(meleeTimer, 1.65f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private Vector3 GetPhase3HandsMidpoint(BossArmStretch armStretch)
    {
        if (armStretch != null)
        {
            if (armStretch.rightHand != null && armStretch.leftHand != null)
                return (armStretch.rightHand.position + armStretch.leftHand.position) * 0.5f + transform.forward * 0.35f;
            if (armStretch.rightHand != null)
                return armStretch.rightHand.position + transform.forward * 0.35f;
        }
        return transform.position + Vector3.up * 2.0f + transform.forward * 1.45f;
    }

    // =====================================================
    // 🌿 NOVO ATAQUE 7: ERUPÇÃO DE RAÍZES PERSEGUIDORAS EM ÁREA (SPELLUPPERCUT — ESTILO JUMP ATTACK!)
    // =====================================================

    public void PerformPhase3ChasingRootsAoE()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3ChasingRootsAoERoutine());
    }

    private IEnumerator Phase3ChasingRootsAoERoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        phase3ChasingRootsCooldownEndTime = Time.time + (phase3FrenzyActivated ? 9.5f : 12.5f);
        BeginDebugAttackTracking("Fase 3: Raízes em Área (SpellUppercut)");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.25f : 1.12f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("SpellUppercut")))
            {
                animator.ResetTrigger("SpellUppercut");
                animator.SetTrigger("SpellUppercut");
                animator.Play("SpellUppercut", 0, 0f);
            }
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            if (playerTransform != null)
            {
                Vector3 toP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (toP.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toP.normalized, Vector3.up);
            }

            PlayPillarSummonSound();
            VFXManager.Play(VFXType.CocoonLeavesBurst, transform.position + Vector3.up * 2.5f, Quaternion.identity);

            yield return new WaitForSeconds(0.55f);
            if (IsDead || IsStunned) yield break;

            int waves = phase3FrenzyActivated ? 6 : 5;
            Vector3 lastEruptionSpot = Vector3.zero;
            bool hasLastSpot = false;
            const float minSpacing = 4.2f;

            for (int w = 0; w < waves; w++)
            {
                if (IsDead || IsStunned) yield break;
                Vector3 rawSpot = playerTransform != null
                    ? ResolveGroundPosition(playerTransform.position, playerTransform.position.y)
                    : ResolveGroundPosition(transform.position + transform.forward * (5.5f + w * minSpacing), transform.position.y);

                // Garante espaçamento maior entre cada erupção de raízes (nunca empilha em cima da anterior!)
                if (hasLastSpot)
                {
                    Vector3 delta = Vector3.ProjectOnPlane(rawSpot - lastEruptionSpot, Vector3.up);
                    if (delta.magnitude < minSpacing)
                    {
                        Vector3 pushDir = delta.sqrMagnitude > 0.04f
                            ? delta.normalized
                            : Quaternion.Euler(0f, w * 72f + UnityEngine.Random.Range(-25f, 25f), 0f) * transform.forward;
                        Vector3 spaced = lastEruptionSpot + pushDir * minSpacing;
                        if (NavMesh.SamplePosition(spaced, out NavMeshHit hitSp, 4.0f, NavMesh.AllAreas))
                            rawSpot = ResolveGroundPosition(hitSp.position, rawSpot.y);
                        else
                            rawSpot = ResolveGroundPosition(spaced, rawSpot.y);
                    }
                }
                lastEruptionSpot = rawSpot;
                hasLastSpot = true;

                StartCoroutine(SingleRootAreaEruptionRoutine(rawSpot, radius: 4.6f, telegraph: 0.68f, dmg: 26));
                yield return new WaitForSeconds(phase3FrenzyActivated ? 0.62f : 0.74f);
            }

            if (showDebugLog) Debug.Log($"[BossController] 🌿 Fase 3 — Raízes Perseguidoras em Área ({waves} ondas bem espaçadas estilo Jump Attack)!");
            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("SpellUppercut", 1.80f));
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.15f : 1.40f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.05f : 1.30f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private static void ApplySharedSpikeTint(GameObject spikeObj, Color baseColor, Color emissionColor)
    {
        if (spikeObj == null) return;
        if (sharedSpikeMpb == null) sharedSpikeMpb = new MaterialPropertyBlock();

        Renderer[] rs = spikeObj.GetComponentsInChildren<Renderer>(true);
        for (int r = 0; r < rs.Length; r++)
        {
            Renderer rend = rs[r];
            if (rend == null || rend is ParticleSystemRenderer || rend is TrailRenderer) continue;
            rend.GetPropertyBlock(sharedSpikeMpb);
            sharedSpikeMpb.SetColor("_BaseColor", baseColor);
            sharedSpikeMpb.SetColor("_Color", baseColor);
            sharedSpikeMpb.SetColor("_EmissionColor", emissionColor);
            rend.SetPropertyBlock(sharedSpikeMpb);
        }
    }

    private IEnumerator SingleRootAreaEruptionRoutine(Vector3 groundCenter, float radius, float telegraph, int dmg)
    {
        GameObject ringGo = new GameObject("VFX_ChasingRootsAoERing");
        ringGo.transform.position = groundCenter + Vector3.up * 0.09f;
        LineRenderer lr = ringGo.AddComponent<LineRenderer>();
        const int segs = 32;
        lr.positionCount = segs;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Material sharedLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedLineMat != null) lr.sharedMaterial = sharedLineMat;

        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }

        float e = 0f;
        while (e < telegraph)
        {
            if (IsDead) { Destroy(ringGo); yield break; }
            e += Time.deltaTime;
            float t = Mathf.Clamp01(e / Mathf.Max(0.1f, telegraph));
            Color c = Color.Lerp(new Color(0.20f, 0.95f, 0.35f, 0.85f), new Color(0.95f, 0.95f, 0.25f, 1f), t);
            lr.startColor = c;
            lr.endColor = c;
            lr.startWidth = Mathf.Lerp(0.16f, 0.36f, t);
            lr.endWidth = lr.startWidth;
            yield return null;
        }
        Destroy(ringGo);
        if (IsDead) yield break;

        // Brota coroa de 11 raízes/espinhos sólidos esmeralda em círculo + impacto AoE único e justo (sem double-hit!)
        GameObject prefabUse = wideSpinhoPrefab;
        if (prefabUse == null && cachedMestreDoSolo != null && cachedMestreDoSolo.espinhoPrefab != null)
        {
            prefabUse = cachedMestreDoSolo.espinhoPrefab;
        }

        List<Transform> roots = new List<Transform>();
        if (prefabUse != null)
        {
            const int rootCount = 11;
            Color rootBase = new Color(0.18f, 0.92f, 0.34f, 1f);
            Color rootEmit = new Color(0.14f, 0.95f, 0.28f, 1f);
            for (int i = 0; i < rootCount; i++)
            {
                float a = (i / (float)rootCount) * Mathf.PI * 2f;
                float rDist = (i == 0) ? 0.3f : radius * UnityEngine.Random.Range(0.45f, 0.88f);
                Vector3 pos = ResolveGroundPosition(groundCenter + new Vector3(Mathf.Cos(a) * rDist, 0f, Mathf.Sin(a) * rDist), groundCenter.y);
                Vector3 under = pos + Vector3.down * 3.2f;
                Quaternion rot = Quaternion.Euler(UnityEngine.Random.Range(-18f, 18f), a * Mathf.Rad2Deg, UnityEngine.Random.Range(-18f, 18f));
                GameObject sp = Instantiate(prefabUse, under, rot);
                Vector3 sc = sp.transform.localScale;
                float mult = (i == 0) ? 1.25f : UnityEngine.Random.Range(0.80f, 1.10f);
                sp.transform.localScale = new Vector3(sc.x * mult, sc.y * mult * 1.2f, sc.z * mult);

                ApplySharedSpikeTint(sp, rootBase, rootEmit);

                // Barreira sólida sem double-hit (o dano único e preciso da área é aplicado logo abaixo em AplicarDanoEKnockbackEmArea!)
                SpikeDamageDealer d = sp.GetComponent<SpikeDamageDealer>() ?? sp.AddComponent<SpikeDamageDealer>();
                d.damage = 0;
                d.eruptionDamageWindow = 0f;
                d.minSolidRadius = 0.65f;
                d.maxSolidRadius = 0.95f;
                roots.Add(sp.transform);
                StartCoroutine(EmergeSingleFastSpikeRoutine(sp.transform, under, pos, 0.09f));
            }
        }

        PlayStompSound();
        VFXManager.Play(VFXType.BossJumpShockwave, groundCenter + Vector3.up * 0.1f, Quaternion.identity, 1.15f);
        VFX_BossShockwave.CriarEfeitoOndaDeChoque(groundCenter + Vector3.up * 0.10f, radius, new Color(0.24f, 1f, 0.36f, 0.96f), new Color(0.10f, 0.55f, 0.15f, 0f), 0.35f, 0.80f);
        AplicarDanoEKnockbackEmArea(groundCenter, radius, dmg, 16.0f, 0.20f);
        TriggerCameraShake(0.28f, 0.18f);

        yield return new WaitForSeconds(1.15f);
        ShatterAllTrackedSpikesCosmetically(roots);
        for (int i = 0; i < roots.Count; i++)
        {
            if (roots[i] != null) Destroy(roots[i].gameObject);
        }
    }

    // =====================================================
    // 🕸️ NOVO ATAQUE (GDD BIOMA 2: PÂNTANO DAS RAÍZES QUÍMICAS): PRISÃO DE CIPÓS QUÍMICOS (VINE SNARE CAGE)
    // =====================================================

    public void PerformPhase3VineCage()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3VineCageRoutine());
    }

    /// <summary>
    /// Prisão de Cipós Químicos (inspirado no Bioma 2 do GDD: Pântano das Raízes Químicas):
    /// Faz brotar uma gaiola circular de raízes químicas (raio 5.8m) cercando o jogador COM UMA BRECHA DE FUGA!
    /// Após 1.25s de fechamento, todas as raízes colapsam para o centro em uma explosão química + pulso de distorção!
    /// </summary>
    private IEnumerator Phase3VineCageRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        phase3VineCageCooldownEndTime = Time.time + (phase3FrenzyActivated ? 11.0f : 14.5f);
        BeginDebugAttackTracking("Fase 3: Prisão de Cipós (Bioma 2)");

        List<Transform> cageRoots = new List<Transform>();
        GameObject collapseRingObj = null;
        GameObject escapeGapArcObj = null;

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.20f : 1.08f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("SpellUppercut")))
            {
                animator.ResetTrigger("SpellUppercut");
                animator.SetTrigger("SpellUppercut");
                animator.Play("SpellUppercut", 0, 0f);
            }
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            if (playerTransform != null)
            {
                Vector3 toP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (toP.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toP.normalized, Vector3.up);
            }

            PlayPillarSummonSound();
            SpawnPhase3CombatCallout("PRISÃO DE RAÍZES!", new Color(0.55f, 1f, 0.35f));

            yield return new WaitForSeconds(0.45f);
            if (IsDead || IsStunned) yield break;

            Vector3 cageCenter = playerTransform != null
                ? ResolveGroundPosition(playerTransform.position, playerTransform.position.y)
                : ResolveGroundPosition(transform.position + transform.forward * 7.5f, transform.position.y);

            const float cageRadius = 5.8f;
            const int totalSlots = 15;
            // Abre uma passagem clara de fuga (3 slots vazios = ~72° livres) com arco luminoso no chão para leitura imediata!
            int gapStartSlot = UnityEngine.Random.Range(0, totalSlots);

            GameObject prefabUse = wideSpinhoPrefab;
            if (prefabUse == null && cachedMestreDoSolo != null && cachedMestreDoSolo.espinhoPrefab != null)
            {
                prefabUse = cachedMestreDoSolo.espinhoPrefab;
            }

            // 1. Ergue o anel da gaiola de raízes químicas ao redor do player (com a brecha aberta!)
            Color cageGreen = new Color(0.18f, 0.95f, 0.34f, 1f);
            Color cageViolet = new Color(0.45f, 0.16f, 0.72f, 1f);
            for (int i = 0; i < totalSlots; i++)
            {
                if (i == gapStartSlot || i == ((gapStartSlot + 1) % totalSlots) || i == ((gapStartSlot + 2) % totalSlots)) continue;

                float ang = (i / (float)totalSlots) * Mathf.PI * 2f;
                Vector3 radialDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 pos = ResolveGroundPosition(cageCenter + radialDir * cageRadius, cageCenter.y);
                Vector3 under = pos + Vector3.down * 3.5f;

                if (prefabUse != null)
                {
                    // Inclina levemente para dentro como garras de gaiola fechando sobre o jogador!
                    Quaternion rot = Quaternion.LookRotation(-radialDir, Vector3.up) * Quaternion.Euler(22f, 0f, 0f);
                    GameObject sp = Instantiate(prefabUse, under, rot);
                    Vector3 sc = sp.transform.localScale;
                    sp.transform.localScale = new Vector3(sc.x * 0.90f, sc.y * 1.45f, sc.z * 0.90f);

                    Color col = (i % 2 == 0) ? cageGreen : cageViolet;
                    ApplySharedSpikeTint(sp, col, col * 1.15f);

                    SpikeDamageDealer d = sp.GetComponent<SpikeDamageDealer>() ?? sp.AddComponent<SpikeDamageDealer>();
                    d.damage = 18;
                    d.eruptionHitRadius = 1.55f;
                    d.minSolidRadius = 0.72f;
                    d.maxSolidRadius = 1.05f;
                    cageRoots.Add(sp.transform);
                    StartCoroutine(EmergeSingleFastSpikeRoutine(sp.transform, under, pos, 0.14f));
                }
            }

            // Arco ciano-esmeralda destacando a saída aberta da gaiola para o jogador ler instantaneamente!
            Material sharedCageLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
            escapeGapArcObj = new GameObject("VFX_VineCageEscapeGap");
            escapeGapArcObj.transform.position = cageCenter + Vector3.up * 0.12f;
            LineRenderer gapLr = escapeGapArcObj.AddComponent<LineRenderer>();
            const int gapSegs = 12;
            gapLr.positionCount = gapSegs + 1;
            gapLr.useWorldSpace = false;
            gapLr.startWidth = 0.28f;
            gapLr.endWidth = 0.28f;
            gapLr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (sharedCageLineMat != null) gapLr.sharedMaterial = sharedCageLineMat;
            Color gapCol = new Color(0.25f, 1f, 0.85f, 0.95f);
            gapLr.startColor = gapCol;
            gapLr.endColor = gapCol;
            float gapAng0 = ((gapStartSlot - 0.35f) / (float)totalSlots) * Mathf.PI * 2f;
            float gapAng1 = ((gapStartSlot + 2.35f) / (float)totalSlots) * Mathf.PI * 2f;
            for (int g = 0; g <= gapSegs; g++)
            {
                float a = Mathf.Lerp(gapAng0, gapAng1, g / (float)gapSegs);
                gapLr.SetPosition(g, new Vector3(Mathf.Cos(a) * cageRadius, 0f, Mathf.Sin(a) * cageRadius));
            }

            TriggerCameraShake(0.24f, 0.16f);

            // 2. Anel interno fechando de 5.8m -> 0.5m por 1.28s avisando o colapso químico da gaiola!
            collapseRingObj = new GameObject("VFX_VineCageCollapseRing");
            collapseRingObj.transform.position = cageCenter + Vector3.up * 0.10f;
            LineRenderer lr = collapseRingObj.AddComponent<LineRenderer>();
            const int segs = 36;
            lr.positionCount = segs;
            lr.loop = true;
            lr.useWorldSpace = false;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (sharedCageLineMat != null) lr.sharedMaterial = sharedCageLineMat;

            float collapseDur = phase3FrenzyActivated ? 1.10f : 1.32f;
            float e = 0f;
            while (e < collapseDur)
            {
                if (IsDead || IsStunned) yield break;
                e += Time.deltaTime;
                float t = Mathf.Clamp01(e / collapseDur);
                float curR = Mathf.Lerp(cageRadius, 0.45f, t);
                Color col = Color.Lerp(new Color(0.26f, 1f, 0.38f, 0.85f), new Color(0.95f, 0.22f, 0.85f, 1f), t);
                lr.startColor = col;
                lr.endColor = col;
                lr.startWidth = Mathf.Lerp(0.16f, 0.34f, t);
                lr.endWidth = lr.startWidth;
                for (int s = 0; s < segs; s++)
                {
                    float a = (s / (float)segs) * Mathf.PI * 2f;
                    lr.SetPosition(s, new Vector3(Mathf.Cos(a) * curR, 0f, Mathf.Sin(a) * curR));
                }
                yield return null;
            }

            Destroy(collapseRingObj);
            collapseRingObj = null;
            if (escapeGapArcObj != null) { Destroy(escapeGapArcObj); escapeGapArcObj = null; }

            // 3. COLAPSO QUÍMICO PARA O CENTRO! Explosão de raízes + pulso de distorção + poça no meio!
            PlaySuperAttack360Sound();
            StartCoroutine(SpawnEnvironmentDistortionPulseRoutine(cageCenter + Vector3.up * 0.8f, maxRadius: cageRadius + 1.8f, duration: 0.48f));
            AcidSpitProjectile.SpawnAcidImpactBurstVFX(cageCenter, cageRadius * 0.85f, new Color(0.28f, 1f, 0.34f, 1f), new Color(0.55f, 0.18f, 0.88f, 1f));
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(cageCenter + Vector3.up * 0.12f, cageRadius, new Color(0.32f, 1f, 0.38f, 0.96f), new Color(0.55f, 0.16f, 0.85f, 0f), 0.38f, 0.95f);
            ShowDebugHitboxWindow(cageCenter, transform.forward, cageRadius - 0.35f, 360f, 0.25f, BossMeleeHitboxShape.Circle);
            AplicarDanoEKnockbackEmArea(cageCenter, cageRadius - 0.35f, 32, 18.0f, 0.24f);
            TriggerCameraShake(0.42f, 0.26f);

            // Estilhaça a gaiola inteira com partículas e deixa uma poça química no centro
            ShatterAllTrackedSpikesCosmetically(cageRoots);
            for (int i = 0; i < cageRoots.Count; i++)
            {
                if (cageRoots[i] != null) Destroy(cageRoots[i].gameObject);
            }
            cageRoots.Clear();

            BossPhase3AcidPuddles puddleCtrl = cachedPhase3Puddles != null ? cachedPhase3Puddles : GetComponent<BossPhase3AcidPuddles>();
            if (puddleCtrl != null) puddleCtrl.SpawnPuddleAt(cageCenter);

            if (showDebugLog) Debug.Log("[BossController] 🕸️ Fase 3 — Prisão de Cipós Químicos (Bioma 2) colapsou!");

            isRecovering = true;
            yield return new WaitForSeconds(0.45f);
        }
        finally
        {
            if (collapseRingObj != null) Destroy(collapseRingObj);
            if (escapeGapArcObj != null) Destroy(escapeGapArcObj);
            for (int i = 0; i < cageRoots.Count; i++)
            {
                if (cageRoots[i] != null) Destroy(cageRoots[i].gameObject);
            }
            cageRoots.Clear();

            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.15f : 1.45f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.10f : 1.35f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    // =====================================================
    // 🦍 NOVO COMPORTAMENTO 8: TAUNT ORGÂNICO (BATER NO PEITO — PUNÍVEL OU BUFF!)
    // =====================================================

    public void PerformPhase3Taunt()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3TauntRoutine());
    }

    private IEnumerator Phase3TauntRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        phase3IsTaunting = true;
        phase3TauntDamageTaken = 0;
        phase3TauntWasInterrupted = false;
        phase3TauntCooldownEndTime = Time.time + 18.0f;
        BeginDebugAttackTracking("Fase 3: Taunt (Bater no Peito)");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = 1.10f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("Taunt")))
            {
                animator.ResetTrigger("Taunt");
                animator.SetTrigger("Taunt");
                animator.Play("Taunt", 0, 0f);
            }
        }

        try
        {
            if (playerTransform != null)
            {
                Vector3 toP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (toP.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toP.normalized, Vector3.up);
            }

            if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();
            float dur = 2.45f;
            float e = 0f;
            bool beat1 = false;
            bool beat2 = false;

            while (e < dur)
            {
                if (IsDead || IsStunned) yield break;
                if (phase3TauntWasInterrupted)
                {
                    phase3IsTaunting = false;
                    ApplyPoiseDamage(65f);
                    SpawnPhase3CombatCallout("PROVOCAÇÃO PUNIDA!", new Color(1f, 0.55f, 0.20f));
                    VFXManager.Play(VFXType.ImpactEyeCandy, transform.position + Vector3.up * 1.8f, Quaternion.identity);
                    TriggerCameraShake(0.22f, 0.14f);
                    yield break;
                }

                e += Time.deltaTime;
                if (!beat1 && e >= 0.65f)
                {
                    beat1 = true;
                    VFX_BossShockwave.CriarEfeitoOndaDeChoque(transform.position + Vector3.up * 1.9f, 2.8f, new Color(0.32f, 1f, 0.40f, 0.75f), new Color(0.15f, 0.65f, 0.20f, 0f), 0.25f, 0.35f);
                    TriggerCameraShake(0.14f, 0.09f);
                }
                if (!beat2 && e >= 1.45f)
                {
                    beat2 = true;
                    VFX_BossShockwave.CriarEfeitoOndaDeChoque(transform.position + Vector3.up * 1.9f, 3.2f, new Color(0.32f, 1f, 0.40f, 0.85f), new Color(0.15f, 0.65f, 0.20f, 0f), 0.25f, 0.40f);
                    TriggerCameraShake(0.18f, 0.11f);
                }
                yield return null;
            }

            // Se o player não puniu o Taunt, Boss ganha 1 carga de fúria (próximo golpe mais agressivo!)
            phase3TauntEnrageCharges = 1;
            SpawnPhase3CombatCallout("FÚRIA ATIVA!", new Color(0.35f, 1f, 0.35f));
            VFXManager.Play(VFXType.CocoonLeavesBurst, transform.position + Vector3.up * 1.6f, Quaternion.identity);
        }
        finally
        {
            phase3IsTaunting = false;
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + 0.65f;
            meleeTimer = 0.55f;
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    // =====================================================
    // 🌵 SALVA DE ESPINHOS TÓXICOS (FASE 3 — REFLETÍVEL COM ESCUDO!)
    // =====================================================

    public void PerformPhase3ThornVolley()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3ThornVolleyRoutine());
    }

    private IEnumerator Phase3ThornVolleyRoutine()
    {
        isCastingSpell = true;
        BeginDebugAttackTracking("Fase 3: Salva Espinhos (2 Ondas)");
        phase3ThornTimer = phase3FrenzyActivated ? 4.2f : 5.2f;
        List<GameObject> sightLines = new List<GameObject>();

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.15f : 1.0f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            animator.ResetTrigger("bossLowAttack");
            animator.ResetTrigger("bossUpAttack");
            animator.ResetTrigger("AcidSpit");
            animator.ResetTrigger("Roar");
            if (animator.HasState(0, Animator.StringToHash("ThornVolley")))
            {
                animator.ResetTrigger("ThornVolley");
                animator.SetTrigger("ThornVolley");
                animator.Play("ThornVolley", 0, 0f);
            }
        }

        try
        {
            EnsureStarSpikeVisualCache();
            if (playerTransform != null)
            {
                Vector3 toP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (toP.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(toP.normalized, Vector3.up);
            }

            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 groundOrigin = ResolveGroundPosition(transform.position, transform.position.y);
            const int wave1Count = 5;
            const float spreadAngle = 68f;

            // Desenha 5 linhas-guia verdes brilhantes no chão apenas se telegraphs estiverem ligados
            if (showGroundTelegraphs)
            {
                for (int i = 0; i < wave1Count; i++)
                {
                    float frac = i / (float)(wave1Count - 1);
                    float ang = Mathf.Lerp(-spreadAngle * 0.5f, spreadAngle * 0.5f, frac);
                    Vector3 dir = Quaternion.Euler(0f, ang, 0f) * fwd;

                    GameObject lineObj = new GameObject("VFX_ThornSightline");
                    lineObj.transform.position = groundOrigin + Vector3.up * 0.09f;
                    LineRenderer lr = lineObj.AddComponent<LineRenderer>();
                    lr.positionCount = 2;
                    lr.useWorldSpace = true;
                    lr.startWidth = 0.14f;
                    lr.endWidth = 0.05f;
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    lr.receiveShadows = false;
                    Material sharedThornSightMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
                    if (sharedThornSightMat != null) lr.sharedMaterial = sharedThornSightMat;
                    lr.startColor = new Color(0.25f, 1f, 0.45f, 0.90f);
                    lr.endColor = new Color(0.25f, 1f, 0.45f, 0.15f);
                    lr.SetPosition(0, groundOrigin + Vector3.up * 0.09f + dir * 1.1f);
                    lr.SetPosition(1, groundOrigin + Vector3.up * 0.09f + dir * 13.0f);
                    sightLines.Add(lineObj);
                }
            }

            yield return new WaitForSeconds(phase3FrenzyActivated ? 0.50f : 0.62f);
            if (IsDead || IsStunned) yield break;

            ClearGameObjectList(sightLines);

            if (bossAudio != null) bossAudio.PlayThornVolley();
            else if (acidSpitSound != null) PlayAcidSpitSound();
            OnThornVolleyTriggered?.Invoke();

            Vector3 spawnPos = phase3ProjectileSpawnPoint != null
                ? phase3ProjectileSpawnPoint.position
                : (transform.position + Vector3.up * 1.35f + fwd * 1.1f);

            // ONDA 1: 5 espinhos tóxicos rápidos em leque (68°)
            float thornSpeed = phase3FrenzyActivated ? 19.5f : 17.0f;
            for (int i = 0; i < wave1Count; i++)
            {
                float frac = i / (float)(wave1Count - 1);
                float ang = Mathf.Lerp(-spreadAngle * 0.5f, spreadAngle * 0.5f, frac);
                Vector3 dir = (Quaternion.Euler(0f, ang, 0f) * fwd).normalized;
                SpawnSingleToxicThorn(spawnPos, dir, thornSpeed);
            }
            TriggerCameraShake(0.20f, 0.12f);

            // ONDA 2 (intercalada nos vãos da Onda 1 — super dinâmica e toda refletível no Escudo!)
            yield return new WaitForSeconds(phase3FrenzyActivated ? 0.22f : 0.30f);
            if (IsDead || IsStunned) yield break;

            if (playerTransform != null)
            {
                Vector3 toP2 = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (toP2.sqrMagnitude > 0.01f) fwd = toP2.normalized;
            }
            spawnPos = phase3ProjectileSpawnPoint != null
                ? phase3ProjectileSpawnPoint.position
                : (transform.position + Vector3.up * 1.35f + fwd * 1.1f);

            const int wave2Count = 4;
            const float spread2 = 52f;
            if (bossAudio != null) bossAudio.PlayThornVolley();
            for (int i = 0; i < wave2Count; i++)
            {
                float frac = i / (float)(wave2Count - 1);
                float ang = Mathf.Lerp(-spread2 * 0.5f, spread2 * 0.5f, frac);
                Vector3 dir = (Quaternion.Euler(0f, ang, 0f) * fwd).normalized;
                SpawnSingleToxicThorn(spawnPos, dir, thornSpeed * 1.06f);
            }

            TriggerCameraShake(0.22f, 0.14f);
            if (showDebugLog) Debug.Log("[BossController] 🌵 Fase 3 — Salva Dupla de Espinhos Tóxicos (5 + 4 intercalados, refletíveis!)");

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("ThornVolley", 1.30f));
        }
        finally
        {
            EndDebugAttackTracking();
            ClearGameObjectList(sightLines);
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.05f : 1.35f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.00f : 1.25f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private void SpawnSingleToxicThorn(Vector3 origin, Vector3 direction, float speed = 17.0f)
    {
        GameObject thornObj = null;
        if (thornVolleyProjectilePrefab != null)
        {
            thornObj = Instantiate(thornVolleyProjectilePrefab, origin, Quaternion.LookRotation(direction));
        }
        else if (cachedStarSpikeMesh != null)
        {
            // Usa a ponta de cristal real do Star.prefab tingida em verde-tóxico bioluminescente!
            thornObj = new GameObject("Boss_ToxicCrystalThorn");
            thornObj.transform.position = origin;
            thornObj.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);

            GameObject vis = new GameObject("Visual");
            vis.transform.SetParent(thornObj.transform, false);
            Vector3 bSize = cachedStarSpikeMesh.bounds.size;
            float maxAxis = Mathf.Max(bSize.x, Mathf.Max(bSize.y, bSize.z));
            float normScale = (maxAxis > 0.0001f) ? (0.82f / maxAxis) : 0.00035f;
            vis.transform.localScale = Vector3.one * normScale;

            MeshFilter mf = vis.AddComponent<MeshFilter>();
            mf.sharedMesh = cachedStarSpikeMesh;
            MeshRenderer mr = vis.AddComponent<MeshRenderer>();
            if (sharedToxicThornMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                sharedToxicThornMat = new Material(sh);
                Color toxicGreen = new Color(0.20f, 0.98f, 0.34f, 1f);
                if (sharedToxicThornMat.HasProperty("_BaseColor")) sharedToxicThornMat.SetColor("_BaseColor", toxicGreen);
                sharedToxicThornMat.color = toxicGreen;
                sharedToxicThornMat.EnableKeyword("_EMISSION");
                sharedToxicThornMat.SetColor("_EmissionColor", new Color(0.25f, 1.55f, 0.35f));
            }
            mr.sharedMaterial = sharedToxicThornMat;

            SphereCollider sc = thornObj.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.36f;

            TrailRenderer tr = thornObj.AddComponent<TrailRenderer>();
            tr.time = 0.26f;
            tr.startWidth = 0.24f;
            tr.endWidth = 0.02f;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Material sharedTrMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
            if (sharedTrMat != null) tr.sharedMaterial = sharedTrMat;
            tr.startColor = new Color(0.30f, 1f, 0.42f, 0.92f);
            tr.endColor = new Color(0.08f, 0.60f, 0.18f, 0f);
        }
        else
        {
            thornObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            thornObj.name = "Boss_ToxicThorn";
            thornObj.transform.position = origin;
            thornObj.transform.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(90f, 0f, 0f);
            thornObj.transform.localScale = new Vector3(0.24f, 0.62f, 0.24f);

            Renderer rend = thornObj.GetComponent<Renderer>();
            if (rend != null)
            {
                if (sharedToxicThornMat == null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    sharedToxicThornMat = new Material(sh);
                    Color toxicGreen = new Color(0.22f, 0.98f, 0.35f, 1f);
                    if (sharedToxicThornMat.HasProperty("_BaseColor")) sharedToxicThornMat.SetColor("_BaseColor", toxicGreen);
                    sharedToxicThornMat.color = toxicGreen;
                    sharedToxicThornMat.EnableKeyword("_EMISSION");
                    sharedToxicThornMat.SetColor("_EmissionColor", new Color(0.25f, 1.4f, 0.35f));
                }
                rend.sharedMaterial = sharedToxicThornMat;
            }

            TrailRenderer tr = thornObj.AddComponent<TrailRenderer>();
            tr.time = 0.25f;
            tr.startWidth = 0.22f;
            tr.endWidth = 0.02f;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Material sharedTrMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
            if (sharedTrMat != null) tr.sharedMaterial = sharedTrMat;
            tr.startColor = new Color(0.35f, 1f, 0.45f, 0.85f);
            tr.endColor = new Color(0.10f, 0.65f, 0.20f, 0f);
        }

        if (thornObj != null)
        {
            Rigidbody rb = thornObj.GetComponent<Rigidbody>();
            if (rb == null) rb = thornObj.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = false;

            CrystalSpikeProjectile proj = thornObj.GetComponent<CrystalSpikeProjectile>();
            if (proj == null) proj = thornObj.AddComponent<CrystalSpikeProjectile>();
            proj.owner = gameObject;
            proj.damage = Mathf.Max(14, thornVolleyDamage);
            proj.Launch(direction, speed, 3.6f);
        }
    }

    // =====================================================
    // 🍄 PULSO DE ESPOROS ANTI-CAMP (FASE 3 — ROAR)
    // =====================================================

    public void PerformPhase3SporePulse()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3SporePulseRoutine());
    }

    private IEnumerator Phase3SporePulseRoutine()
    {
        isCastingSpell = true;
        BeginDebugAttackTracking("Fase 3: Pulso Esporos");
        phase3SporeCooldownEndTime = Time.time + (phase3FrenzyActivated ? 7.2f : 8.8f);

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.15f : 1.0f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("Roar")))
            {
                animator.ResetTrigger("Roar");
                animator.SetTrigger("Roar");
                animator.Play("Roar", 0, 0f);
            }
        }

        try
        {
            EnsureStarSpikeVisualCache();
            Vector3 groundCenter = ResolveGroundPosition(transform.position, transform.position.y);
            const float sporeRadius = 6.2f;
            GameObject ring = CreateGroundCircleTelegraph(groundCenter, sporeRadius, new Color(0.25f, 1f, 0.38f, 0.90f));
            LineRenderer ringLr = ring != null ? ring.GetComponent<LineRenderer>() : null;

            float windup = phase3FrenzyActivated ? 0.65f : 0.78f;
            float elapsed = 0f;
            while (elapsed < windup)
            {
                if (IsDead || IsStunned) yield break;
                elapsed += Time.deltaTime;
                if (ringLr != null && elapsed > windup * 0.55f)
                {
                    float pulse = (Mathf.Sin(elapsed * 34f) + 1f) * 0.5f;
                    Color c = Color.Lerp(new Color(0.25f, 1f, 0.38f, 0.95f), Color.white, pulse * 0.6f);
                    ringLr.startColor = c;
                    ringLr.endColor = c;
                }
                yield return null;
            }

            ClearActiveMeleeTelegraph();
            if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();
            VFXManager.Play(VFXType.CocoonLeavesBurst, groundCenter + Vector3.up * 1.2f, Quaternion.identity);
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(groundCenter + Vector3.up * 0.06f, sporeRadius, new Color(0.25f, 1f, 0.38f, 0.95f), new Color(0.08f, 0.55f, 0.15f, 0f), 0.42f, 0.95f);
            ShowDebugHitboxWindow(groundCenter, transform.forward, sporeRadius, 360f, 0.32f, BossMeleeHitboxShape.Circle);
            AplicarDanoEKnockbackEmArea(groundCenter, sporeRadius, 30, 18.0f, 0.20f);
            TriggerCameraShake(0.38f, 0.24f);

            // Dispara 6 esporos tóxicos em anel 360° (lentos, legíveis e refletíveis no Escudo!)
            int orbCount = phase3FrenzyActivated ? 8 : 6;
            float startDeg = UnityEngine.Random.Range(0f, 360f);
            Vector3 orbSpawnBase = groundCenter + Vector3.up * 1.30f;
            for (int i = 0; i < orbCount; i++)
            {
                float rad = (startDeg + i * (360f / orbCount)) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)).normalized;
                SpawnSingleToxicThorn(orbSpawnBase + dir * 1.1f, dir, 11.5f);
            }

            // Deixa 3 poças ácidas na borda externa do pulso
            BossPhase3AcidPuddles puddleCtrl = GetComponent<BossPhase3AcidPuddles>();
            if (puddleCtrl != null)
            {
                float baseAng = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
                for (int i = 0; i < 3; i++)
                {
                    float a = baseAng + i * (Mathf.PI * 2f / 3f);
                    Vector3 pt = ResolveGroundPosition(groundCenter + new Vector3(Mathf.Cos(a) * 4.6f, 0f, Mathf.Sin(a) * 4.6f), groundCenter.y);
                    puddleCtrl.SpawnPuddleAt(pt);
                }
            }

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("Roar", 1.35f));
        }
        finally
        {
            EndDebugAttackTracking();
            ClearActiveMeleeTelegraph();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.25f : 1.50f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.20f : 1.45f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    // =====================================================
    // 🌿 NOVOS ATAQUES DA FASE 3 (BOTE TÓXICA, RAÍZES EM TRIDENTE & FRENESI < 16% HP)
    // =====================================================

    public void PerformPhase3VineLunge()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3VineLungeRoutine());
    }

    /// <summary>
    /// Bote Tático (Shunpo / Teletransporte Anime da Fase 3):
    ///  • Funciona de QUALQUER distância do mapa (sem limite de alcance!).
    ///  • Executa uma sequência desnorteante de 2 a 8 saltos (limite máximo 8, inclusive no Frenesi) teleportando em volta do player
    ///    com ângulos opostos, rastro luminoso (speedlines), pós-imagens, aparições-finta e leve cooldown entre saltos!
    ///  • Em aparições surpresa (até 2 no normal, 3 no Frenesi, escalando com a qtd. de saltos), brilha um glint dourado-esmeralda
    ///    e desfere ataques rápidos (Low / Uppercut) antes de sumir novamente — terminando num golpe final punível!
    /// </summary>
    private IEnumerator Phase3VineLungeRoutine()
    {
        if (!CanInitiateAction) yield break;

        isAttacking = true;
        isTeleporting = true;
        isSprinting = false;
        phase3LungeCooldownEndTime = Time.time + (phase3FrenzyActivated ? 11.5f : 14.5f);
        BeginDebugAttackTracking("Fase 3: Bote Tático (Shunpo!)");

        bool agentWasEnabledAtStart = (agent != null && agent.enabled);
        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }

        BossArmStretch armStretch = cachedArmStretch != null ? cachedArmStretch : (GetComponent<BossArmStretch>() ?? GetComponentInChildren<BossArmStretch>());

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            if (playerTransform == null) yield break;

            // 0. POSTURA DE DISPARO ANIME (0.28s): aviso rápido de que a tempestade de teleportes começou!
            Vector3 initLook = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
            if (initLook.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(initLook.normalized, Vector3.up);

            if (animator != null)
            {
                animator.speed = 1.45f;
                animator.SetBool("IsWalking", false);
                animator.SetBool("isSprinting", false);
                animator.SetFloat("Speed", 0f);
                if (animator.HasState(0, Animator.StringToHash("Dodge")))
                    animator.Play("Dodge", 0, 0f);
                else if (animator.HasState(0, Animator.StringToHash("Roar")))
                    animator.Play("Roar", 0, 0f);
            }

            SpawnPhase3CombatCallout("BOTE TÁTICO!", new Color(0.32f, 1f, 0.58f));
            PlayRefractionSound();
            VFXManager.Play(VFXType.CocoonLeavesBurst, transform.position + Vector3.up * 1.2f, Quaternion.identity);
            StartCoroutine(SpawnEnvironmentDistortionPulseRoutine(transform.position + Vector3.up * 1.1f, maxRadius: 4.5f, duration: 0.28f));
            TriggerCameraShake(0.14f, 0.10f);

            float preElap = 0f;
            while (preElap < 0.28f)
            {
                if (IsDead || IsStunned) yield break;
                preElap += Time.deltaTime;
                yield return null;
            }

            // 1. SORTEIA ENTRE 2 E 8 SALTOS (limite estrito de 8!) E QUAIS APARIÇÕES SERÃO ATAQUES SURPRESA!
            int minJumps = Mathf.Clamp(p3TacticalBlinkMinJumps, 2, 8);
            int maxJumps = Mathf.Clamp(p3TacticalBlinkMaxJumps, minJumps, 8);
            if (phase3FrenzyActivated)
            {
                minJumps = Mathf.Clamp(Mathf.Max(minJumps, 4), 2, 8);
                maxJumps = 8;
            }
            int totalJumps = Mathf.Clamp(UnityEngine.Random.Range(minJumps, maxJumps + 1), 2, 8);

            int maxAllowedStrikes = totalJumps <= 3 ? 1 : (totalJumps <= 6 ? 2 : 3);
            int desiredStrikes = Mathf.Clamp(
                phase3FrenzyActivated ? p3TacticalBlinkStrikesFrenzy : p3TacticalBlinkStrikesNormal,
                1,
                maxAllowedStrikes);

            HashSet<int> strikeIndices = SelectTacticalBlinkStrikeIndices(totalJumps, desiredStrikes);

            // Ângulo inicial em relação ao player (permite vir de QUALQUER distância da arena!)
            Vector3 fromPlayerInit = Vector3.ProjectOnPlane(transform.position - playerTransform.position, Vector3.up);
            float currentOrbitDeg = fromPlayerInit.sqrMagnitude > 0.04f
                ? Mathf.Atan2(fromPlayerInit.z, fromPlayerInit.x) * Mathf.Rad2Deg
                : UnityEngine.Random.Range(0f, 360f);

            bool nextStrikeIsUppercut = (UnityEngine.Random.value < 0.35f);
            int baseDmg = phaseConfig != null ? phaseConfig.baseMeleeDamage : 28;
            int strikesPerformed = 0;

            for (int jump = 0; jump < totalJumps; jump++)
            {
                if (IsDead || IsStunned || playerTransform == null) yield break;

                bool isStrikeJump = strikeIndices.Contains(jump);
                bool isFinalJump = (jump == totalJumps - 1);
                Vector3 departurePos = transform.position;
                Quaternion departureRot = transform.rotation;

                // Deixa pós-imagem translúcida (after-image anime) no ponto de saída antes de sumir!
                Color afterImgCol = isStrikeJump
                    ? new Color(0.55f, 1f, 0.35f, 0.75f)
                    : new Color(0.18f, 0.96f, 0.58f, 0.65f);
                SpawnMirrorHuntHologram(departurePos, departureRot, 0.48f, afterImgCol, 0.62f, isDecoy: false, smoothFadeOut: true);

                // Desaparece num flash rápido (0.08s) — invulnerável só durante a dobra espacial!
                phase3IsDodging = true;
                phase3VisualsHiddenForBurrow = true;
                SetPhase3VisualRenderersEnabled(false);

                // Calcula ponto de aparição DESNORTEANTE em volta do player (sem limite de distância do Boss!)
                Vector3 playerCenter = playerTransform.position;
                float angleStep = UnityEngine.Random.Range(115f, 245f);
                if (isStrikeJump)
                {
                    // Em saltos de ataque, favorece aparecer nas costas ou flanco cego do jogador!
                    Vector3 pBack = Vector3.ProjectOnPlane(-playerTransform.forward, Vector3.up);
                    float backDeg = pBack.sqrMagnitude > 0.01f
                        ? Mathf.Atan2(pBack.z, pBack.x) * Mathf.Rad2Deg
                        : (currentOrbitDeg + angleStep);
                    currentOrbitDeg = backDeg + UnityEngine.Random.Range(-65f, 65f);
                }
                else
                {
                    currentOrbitDeg = (currentOrbitDeg + angleStep) % 360f;
                }

                float desiredRadius = isStrikeJump
                    ? UnityEngine.Random.Range(2.9f, 3.9f)
                    : UnityEngine.Random.Range(4.4f, 8.2f);

                Vector3 arrivalPos = SampleTacticalBlinkSpotAroundPlayer(playerCenter, currentOrbitDeg, desiredRadius, departurePos);

                // Speedline anime ligando saída -> chegada instantaneamente!
                Color streakCol = isStrikeJump
                    ? new Color(0.95f, 1f, 0.42f, 0.96f)
                    : new Color(0.24f, 1f, 0.62f, 0.90f);
                StartCoroutine(SpawnAnimeBlinkStreakRoutine(departurePos + Vector3.up * 1.45f, arrivalPos + Vector3.up * 1.45f, streakCol, 0.24f));

                float voidTime = phase3FrenzyActivated ? 0.065f : 0.085f;
                yield return new WaitForSeconds(voidTime);
                if (IsDead || IsStunned) yield break;

                // Teleporta de forma 100% garantida (funciona com ou sem NavMesh e de qualquer distância!)
                WarpBossPositionReliable(arrivalPos);

                Vector3 aimPlayer = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (aimPlayer.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.LookRotation(aimPlayer.normalized, Vector3.up);

                SetPhase3VisualRenderersEnabled(true);
                phase3VisualsHiddenForBurrow = false;
                phase3IsDodging = false;

                // Pitch crescente a cada salto criando tensão anime!
                float pitchBoost = Mathf.Lerp(0.98f, 1.35f, jump / (float)Mathf.Max(1, totalJumps - 1));
                if (refractionSound != null) PlaySound(refractionSound, 0.68f, pitchBoost, pitchBoost + 0.05f);
                else PlayRefractionSound();

                VFXManager.Play(VFXType.CocoonLeavesBurst, transform.position + Vector3.up * 1.15f, Quaternion.identity, 0.72f);

                if (!isStrikeJump)
                {
                    // === APARIÇÃO-FINTA DESNORTEANTE COM LEVE COOLDOWN ENTRE TELEPORTES ===
                    if (animator != null)
                    {
                        animator.speed = 1.45f;
                        string feintState = (jump % 3 == 0) ? "Dodge" : ((jump % 3 == 1) ? "Attack_Low" : "Roar");
                        if (animator.HasState(0, Animator.StringToHash(feintState)))
                            animator.Play(feintState, 0, UnityEngine.Random.Range(0.05f, 0.22f));
                    }

                    // 40% de chance de projetar uma miragem falsa no lado oposto ao mesmo tempo para confundir ainda mais!
                    if (jump > 0 && UnityEngine.Random.value < 0.40f)
                    {
                        Vector3 decoyPos = SampleTacticalBlinkSpotAroundPlayer(playerCenter, currentOrbitDeg + 180f + UnityEngine.Random.Range(-28f, 28f), UnityEngine.Random.Range(4.6f, 7.6f), arrivalPos);
                        Vector3 decoyLook = Vector3.ProjectOnPlane(playerCenter - decoyPos, Vector3.up);
                        Quaternion decoyRot = decoyLook.sqrMagnitude > 0.01f ? Quaternion.LookRotation(decoyLook.normalized, Vector3.up) : transform.rotation;
                        SpawnMirrorHuntHologram(decoyPos, decoyRot, 0.34f, new Color(0.16f, 0.92f, 0.55f, 0.55f), 0.48f, isDecoy: true, smoothFadeOut: true);
                    }

                    // Leve cooldown configurável entre os teleportes (~0.36s–0.48s normal, ~0.29s–0.39s no Frenesi)
                    float baseInterval = Mathf.Clamp(p3TacticalBlinkInterval, 0.15f, 1.2f);
                    float holdDur = baseInterval * (phase3FrenzyActivated ? UnityEngine.Random.Range(0.72f, 0.92f) : UnityEngine.Random.Range(0.86f, 1.14f));
                    float hElap = 0f;
                    while (hElap < holdDur)
                    {
                        if (IsDead || IsStunned) yield break;
                        hElap += Time.deltaTime;
                        HandleRotationSmooth(turnSmoothSpeed * 2.2f);
                        yield return null;
                    }
                }
                else
                {
                    // === APARIÇÃO DE ATAQUE SURPRESA (ESTILO ANIME!) ===
                    strikesPerformed++;
                    bool useUppercut = isFinalJump ? (strikesPerformed % 2 == 0) : nextStrikeIsUppercut;
                    nextStrikeIsUppercut = !nextStrikeIsUppercut;

                    // Glint dourado-esmeralda inconfundível avisando que ESSA aparição vai golpear (dá pra dar Perfect Dash!)
                    VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.55f, Quaternion.identity, 0.90f);
                    VFX_BossShockwave.CriarEfeitoOndaDeChoque(
                        ResolveGroundPosition(transform.position, transform.position.y) + Vector3.up * 0.10f,
                        3.8f,
                        new Color(1f, 0.92f, 0.30f, 0.95f),
                        new Color(0.20f, 1f, 0.45f, 0f),
                        0.24f,
                        0.42f);
                    TriggerCameraShake(0.18f, 0.12f);

                    string animState = useUppercut ? "Attack_Uppercut" : "Attack_Low";
                    string swingKey = useUppercut ? "bossUpAttack" : "bossLowAttack";
                    int armMode = useUppercut ? p3UpStretchArmMode : p3LowStretchArmMode;
                    float strikeAnimSpd = phase3FrenzyActivated ? 1.55f : 1.38f;
                    float strikeWindup = isFinalJump
                        ? (phase3FrenzyActivated ? 0.34f : 0.40f)
                        : (phase3FrenzyActivated ? 0.30f : 0.36f);

                    if (animator != null)
                    {
                        animator.speed = strikeAnimSpd;
                        float startNorm = useUppercut ? 0.14f : 0.12f;
                        if (animator.HasState(0, Animator.StringToHash(animState)))
                            animator.Play(animState, 0, startNorm);
                    }
                    if (bossAudio != null) bossAudio.PlayAttackSwing(swingKey);

                    TriggerPhase3ArmStretchByMode(
                        armStretch,
                        armMode,
                        useUppercut ? p3UpArmStretchMultiplier : p3LowArmStretchMultiplier,
                        0.36f,
                        Mathf.Max(0.05f, strikeWindup - 0.11f));

                    Vector3 lockedStrikeFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    if (lockedStrikeFwd.sqrMagnitude < 0.001f) lockedStrikeFwd = Vector3.forward;

                    float wElap = 0f;
                    bool trailLit = false;
                    while (wElap < strikeWindup)
                    {
                        if (IsDead || IsStunned) yield break;
                        wElap += Time.deltaTime;
                        if (wElap <= strikeWindup * 0.45f)
                        {
                            HandleRotationSmooth(turnSmoothSpeed * 2.4f);
                            Vector3 fNow = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                            if (fNow.sqrMagnitude > 0.001f) lockedStrikeFwd = fNow.normalized;
                        }
                        if (!trailLit && wElap >= strikeWindup * 0.48f)
                        {
                            trailLit = true;
                            EnablePhase3HandTrailByMode(armMode);
                        }
                        yield return null;
                    }

                    // Executa o golpe anime com VFX cortante + Hitbox 1:1!
                    int strikeDmg = isFinalJump ? (baseDmg + 4) : Mathf.Max(20, baseDmg - 4);
                    float strikeRange = useUppercut ? Mathf.Min(p3UpHitRange, 7.6f) : Mathf.Min(p3LowHitRange, 5.8f);
                    float strikeHalfAngle = useUppercut ? p3UpHitHalfAngle : p3LowHitHalfAngle;
                    BossMeleeHitboxShape strikeShape = useUppercut ? p3UpHitboxShape : p3LowHitboxShape;
                    float strikeRectW = useUppercut ? p3UpRectWidth : p3LowRectWidth;
                    float hitboxWin = 0.22f;

                    Vector3 vfxPos = transform.position + lockedStrikeFwd * Mathf.Clamp(strikeRange * 0.42f, 2.0f, 3.6f) + Vector3.up * 1.25f;
                    VFXManager.Play(useUppercut ? VFXType.BossPunchImpact : VFXType.BossSwipeImpact, vfxPos, Quaternion.LookRotation(lockedStrikeFwd, Vector3.up));
                    if (useUppercut && strikeShape == BossMeleeHitboxShape.Rectangle)
                        SpawnPhase3UppercutSlamVFX(transform.position, lockedStrikeFwd, strikeRange, strikeRectW);
                    else
                        SpawnBossMeleeArcVFX(strikeRange, strikeHalfAngle * 2f, isFinalJump ? new Color(1f, 0.92f, 0.28f, 0.98f) : new Color(0.28f, 1f, 0.48f, 0.96f));

                    if (isFinalJump)
                    {
                        StartCoroutine(SpawnEnvironmentDistortionPulseRoutine(transform.position + Vector3.up * 1.0f, maxRadius: 6.5f, duration: 0.36f));
                    }

                    EnablePhase3HandHitboxByMode(armMode, hitboxWin, strikeDmg, isFinalJump ? 18f : 14f, strikeRange, strikeHalfAngle, strikeShape, strikeRectW);
                    ShowDebugHitboxWindow(ResolveGroundPosition(transform.position, transform.position.y), lockedStrikeFwd, strikeRange, strikeHalfAngle * 2f, hitboxWin, strikeShape, strikeRectW);
                    TriggerCameraShake(isFinalJump ? 0.34f : 0.24f, isFinalJump ? 0.22f : 0.15f);

                    if (!isFinalJump)
                    {
                        // Leve respiro após golpe intermediário antes do próximo teleporte
                        float postMid = Mathf.Max(0.32f, p3TacticalBlinkInterval * 0.95f);
                        float pmElap = 0f;
                        while (pmElap < postMid)
                        {
                            if (IsDead || IsStunned) yield break;
                            pmElap += Time.deltaTime;
                            yield return null;
                        }
                        DesativarTodosOsTrails();
                    }
                    else
                    {
                        // Golpe final: abre janela clara de recuperação para o jogador contra-atacar!
                        isRecovering = true;
                        float finWait = 0.68f;
                        float fwElap = 0f;
                        while (fwElap < finWait)
                        {
                            if (IsDead || IsStunned) yield break;
                            fwElap += Time.deltaTime;
                            yield return null;
                        }
                    }
                }
            }

            if (showDebugLog) Debug.Log($"[BossController] ⚡ Fase 3 — Bote Tático (Shunpo Anime: {totalJumps} saltos, {strikesPerformed} ataques surpresa) concluído!");
        }
        finally
        {
            phase3IsDodging = false;
            if (phase3VisualsHiddenForBurrow)
            {
                SetPhase3VisualRenderersEnabled(true);
                phase3VisualsHiddenForBurrow = false;
            }
            DesativarTodosOsTrails();
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isTeleporting = false;
            isAttacking = false;
            activeActionCoroutine = null;

            meleeTimer = phase3FrenzyActivated ? 1.15f : 1.40f;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.10f : 1.35f);

            if (agent != null)
            {
                if (agentWasEnabledAtStart && !agent.enabled)
                {
                    int mask = agent.areaMask;
                    if (NavMesh.SamplePosition(transform.position, out NavMeshHit restoreHit, 8.0f, mask))
                    {
                        transform.position = restoreHit.position;
                        Physics.SyncTransforms();
                    }
                    agent.enabled = true;
                }
                if (agent.enabled)
                {
                    agent.updateRotation = true;
                    if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                        agent.isStopped = false;
                }
            }
        }
    }

    /// <summary>
    /// Teleporta a raiz do Boss de forma 100% confiável (evita ficar preso no lugar ou ser puxado de volta
    /// pelo NavMeshAgent quando Warp falha ou o destino está fora do NavMesh!).
    /// </summary>
    private void WarpBossPositionReliable(Vector3 targetPos)
    {
        if (agent != null)
        {
            int mask = agent.areaMask;
            bool wasEnabled = agent.enabled;

            if (NavMesh.SamplePosition(targetPos, out NavMeshHit navHit, 5.0f, mask))
            {
                Vector3 snapped = navHit.position;
                if (wasEnabled && agent.isOnNavMesh && agent.Warp(snapped))
                {
                    transform.position = snapped;
                    Physics.SyncTransforms();
                    return;
                }

                // Se estava fora do NavMesh ou Warp recusou, reinicia o agente já posicionado no destino
                agent.enabled = false;
                transform.position = snapped;
                Physics.SyncTransforms();
                if (wasEnabled)
                {
                    agent.enabled = true;
                    if (agent.isOnNavMesh)
                    {
                        agent.Warp(snapped);
                        agent.isStopped = true;
                        agent.velocity = Vector3.zero;
                        agent.updateRotation = false;
                    }
                }
                return;
            }

            // Sem NavMesh próximo ao destino: desativa o NavMeshAgent durante o salto para que ele NÃO puxe
            // transform.position de volta no próximo frame (o finally restaura o agente ao fim do ataque!)
            if (agent.enabled)
            {
                agent.enabled = false;
            }
            transform.position = targetPos;
            Physics.SyncTransforms();
            return;
        }

        transform.position = targetPos;
        Physics.SyncTransforms();
    }

    private static HashSet<int> SelectTacticalBlinkStrikeIndices(int totalJumps, int desiredStrikes)
    {
        HashSet<int> strikes = new HashSet<int>();
        if (totalJumps <= 0 || desiredStrikes <= 0) return strikes;

        // O último salto SEMPRE fecha o Shunpo com um golpe final dramático!
        strikes.Add(totalJumps - 1);
        int remaining = desiredStrikes - 1;
        if (remaining <= 0 || totalJumps <= 3) return strikes;

        // Distribui os golpes surpresa intermediários com espaçamento entre eles (funciona de 4 até 8 saltos!)
        List<int> candidates = new List<int>();
        for (int i = 1; i <= totalJumps - 3; i++) candidates.Add(i);

        int attempts = 0;
        while (remaining > 0 && candidates.Count > 0 && attempts < 24)
        {
            attempts++;
            int pickIdx = UnityEngine.Random.Range(0, candidates.Count);
            int chosen = candidates[pickIdx];
            candidates.RemoveAt(pickIdx);

            bool tooClose = false;
            foreach (int existing in strikes)
            {
                if (Mathf.Abs(existing - chosen) < 2) { tooClose = true; break; }
            }
            if (tooClose) continue;

            strikes.Add(chosen);
            remaining--;
        }
        return strikes;
    }

    private Vector3 SampleTacticalBlinkSpotAroundPlayer(Vector3 playerPos, float preferredAngleDeg, float desiredRadius, Vector3 departurePos)
    {
        int areaMask = (agent != null) ? agent.areaMask : NavMesh.AllAreas;
        float[] angleOffsets = { 0f, 38f, -38f, 78f, -78f, 122f, -122f, 165f };
        float[] radiusScales = { 1.0f, 0.80f, 1.25f };
        Vector3 bestFarEnough = Vector3.zero;
        bool hasAnyValidNav = false;

        for (int r = 0; r < radiusScales.Length; r++)
        {
            float radDist = Mathf.Max(2.5f, desiredRadius * radiusScales[r]);
            for (int a = 0; a < angleOffsets.Length; a++)
            {
                float rad = (preferredAngleDeg + angleOffsets[a]) * Mathf.Deg2Rad;
                Vector3 candidate = playerPos + new Vector3(Mathf.Cos(rad) * radDist, 0f, Mathf.Sin(rad) * radDist);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5.0f, areaMask))
                {
                    float distToPlayer = Vector3.Distance(
                        new Vector3(hit.position.x, 0f, hit.position.z),
                        new Vector3(playerPos.x, 0f, playerPos.z));
                    float distFromDeparture = Vector3.Distance(
                        new Vector3(hit.position.x, 0f, hit.position.z),
                        new Vector3(departurePos.x, 0f, departurePos.z));

                    if (distToPlayer >= 2.1f)
                    {
                        if (!hasAnyValidNav)
                        {
                            bestFarEnough = hit.position;
                            hasAnyValidNav = true;
                        }
                        // Garante que realmente mudou bastante de posição (nunca fica parado no mesmo lugar!)
                        if (distFromDeparture >= 2.6f)
                        {
                            return hit.position;
                        }
                    }
                }
            }
        }

        if (hasAnyValidNav)
        {
            return bestFarEnough;
        }

        // Fallback SEM NavMesh: posiciona diretamente na órbita ao redor do player no solo (NUNCA retorna departurePos!)
        float fbRad = preferredAngleDeg * Mathf.Deg2Rad;
        Vector3 directOrbit = playerPos + new Vector3(Mathf.Cos(fbRad) * desiredRadius, 0f, Mathf.Sin(fbRad) * desiredRadius);
        return ResolveGroundPosition(directOrbit, playerPos.y);
    }

    private IEnumerator SpawnAnimeBlinkStreakRoutine(Vector3 fromPos, Vector3 toPos, Color streakColor, float duration)
    {
        GameObject streakGo = new GameObject("VFX_AnimeBlinkStreak");
        LineRenderer lr = streakGo.AddComponent<LineRenderer>();
        lr.positionCount = 3;
        lr.useWorldSpace = true;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material sharedMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedMat != null) lr.sharedMaterial = sharedMat;

        Vector3 mid = (fromPos + toPos) * 0.5f;
        Vector3 dir = toPos - fromPos;
        Vector3 side = dir.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, dir.normalized).normalized : Vector3.right;
        mid += side * UnityEngine.Random.Range(-0.85f, 0.85f) + Vector3.up * UnityEngine.Random.Range(-0.25f, 0.55f);

        lr.SetPosition(0, fromPos);
        lr.SetPosition(1, mid);
        lr.SetPosition(2, toPos);

        float e = 0f;
        float safeDur = Mathf.Max(0.06f, duration);
        while (e < safeDur && streakGo != null)
        {
            e += Time.deltaTime;
            float t = Mathf.Clamp01(e / safeDur);
            float alpha = 1f - t * t;
            float w = Mathf.Lerp(0.42f, 0.03f, t);
            lr.startWidth = w * 0.45f;
            lr.endWidth = w;
            lr.startColor = new Color(streakColor.r, streakColor.g, streakColor.b, alpha * 0.45f);
            lr.endColor = new Color(1f, 1f, 1f, alpha);
            yield return null;
        }
        if (streakGo != null) Destroy(streakGo);
    }

    public void PerformPhase3ToxicRoots()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(Phase3ToxicRootsRoutine());
    }

    /// <summary>
    /// Raízes Tóxicas em Tridente (Fase 3 — Controle de Arena / Anti-Kiting):
    /// Telegrafa 3 linhas verdes divergentes (-28°, 0°, +28°, 18m) e faz brotar espinhos/raízes sólidas em cascata!
    /// </summary>
    private IEnumerator Phase3ToxicRootsRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        phase3RootsCooldownEndTime = Time.time + (phase3FrenzyActivated ? 8.0f : 10.5f);
        BeginDebugAttackTracking("Fase 3: Raízes Tridente");
        List<GameObject> telegraphs = new List<GameObject>();
        List<Transform> spawnedRoots = new List<Transform>();

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = phase3FrenzyActivated ? 1.25f : 1.10f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("Roar")))
            {
                animator.ResetTrigger("Roar");
                animator.SetTrigger("Roar");
                animator.Play("Roar", 0, 0f);
            }
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            if (playerTransform != null)
            {
                Vector3 toP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (toP.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toP.normalized, Vector3.up);
            }

            Vector3 origin = ResolveGroundPosition(transform.position, transform.position.y);
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float[] prongAngles = phase3FrenzyActivated
                ? new float[] { -36f, -18f, 0f, 18f, 36f }
                : new float[] { -28f, 0f, 28f };
            const float tridentLen = 19.0f;

            // 1. Linhas de fissura verde-ácida no chão (espinhos emergindo do solo SEMPRE mostram indicador!)
            Material sharedTridentLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
            for (int p = 0; p < prongAngles.Length; p++)
            {
                Vector3 dir = Quaternion.Euler(0f, prongAngles[p], 0f) * fwd;
                GameObject lineGo = new GameObject("VFX_ToxicRootLine");
                lineGo.transform.position = origin + Vector3.up * 0.10f;
                LineRenderer lr = lineGo.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.useWorldSpace = true;
                lr.startWidth = 0.60f;
                lr.endWidth = 0.28f;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                if (sharedTridentLineMat != null) lr.sharedMaterial = sharedTridentLineMat;
                lr.startColor = new Color(0.22f, 1f, 0.38f, 0.95f);
                lr.endColor = new Color(0.75f, 0.18f, 0.95f, 0.85f);
                lr.SetPosition(0, origin + Vector3.up * 0.10f + dir * 1.5f);
                lr.SetPosition(1, origin + Vector3.up * 0.10f + dir * tridentLen);
                telegraphs.Add(lineGo);
            }

            if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();
            TriggerCameraShake(0.22f, 0.12f);

            yield return new WaitForSeconds(phase3FrenzyActivated ? 0.46f : 0.56f);
            if (IsDead || IsStunned) yield break;

            ClearGameObjectList(telegraphs);

            GameObject prefabUse = wideSpinhoPrefab;
            if (prefabUse == null && cachedMestreDoSolo != null && cachedMestreDoSolo.espinhoPrefab != null)
            {
                prefabUse = cachedMestreDoSolo.espinhoPrefab;
            }

            PlaySuperAttack360Sound();
            Color emeraldBase = new Color(0.22f, 0.96f, 0.38f, 1f);
            Color emeraldEmit = new Color(0.18f, 1.10f, 0.30f, 1f);
            const int stepsPerProng = 7;
            for (int step = 0; step < stepsPerProng; step++)
            {
                if (IsDead || IsStunned) yield break;
                float dist = 2.6f + step * 2.55f;

                for (int p = 0; p < prongAngles.Length; p++)
                {
                    Vector3 dir = Quaternion.Euler(0f, prongAngles[p], 0f) * fwd;
                    Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                    Vector3 rawPos = origin + dir * dist + right * UnityEngine.Random.Range(-0.55f, 0.55f);
                    Vector3 targetGround = ResolveGroundPosition(rawPos, origin.y);
                    Vector3 startUnder = targetGround + Vector3.down * 3.0f;

                    if (prefabUse != null)
                    {
                        Quaternion rot = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(UnityEngine.Random.Range(16f, 28f), UnityEngine.Random.Range(-18f, 18f), 0f);
                        GameObject spikeObj = Instantiate(prefabUse, startUnder, rot);
                        Vector3 sc = spikeObj.transform.localScale;
                        float rSz = UnityEngine.Random.Range(0.75f, 1.05f);
                        spikeObj.transform.localScale = new Vector3(sc.x * rSz, sc.y * (rSz * 1.15f), sc.z * rSz);

                        // Tinge via MaterialPropertyBlock (zero duplicação de Material / zero vazamento de VRAM!)
                        ApplySharedSpikeTint(spikeObj, emeraldBase, emeraldEmit);

                        SpikeDamageDealer dealer = spikeObj.GetComponent<SpikeDamageDealer>();
                        if (dealer == null) dealer = spikeObj.AddComponent<SpikeDamageDealer>();
                        dealer.damage = 28;
                        dealer.eruptionHitRadius = 1.85f;
                        dealer.minSolidRadius = 0.85f;
                        dealer.maxSolidRadius = 1.25f;

                        spawnedRoots.Add(spikeObj.transform);
                        StartCoroutine(EmergeSingleFastSpikeRoutine(spikeObj.transform, startUnder, targetGround, 0.08f));
                    }
                }

                if (step % 2 == 0) TriggerCameraShake(0.12f, 0.09f);
                yield return new WaitForSeconds(0.055f);
            }

            if (showDebugLog) Debug.Log($"[BossController] 🌿 Fase 3 — Tridente de Raízes Tóxicas ({prongAngles.Length} fileiras, {spawnedRoots.Count} espinhos sólidos)!");

            yield return new WaitForSeconds(1.00f);
            ShatterAllTrackedSpikesCosmetically(spawnedRoots);

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("Roar", 1.25f));
        }
        finally
        {
            EndDebugAttackTracking();
            ClearGameObjectList(telegraphs);
            for (int i = 0; i < spawnedRoots.Count; i++)
            {
                if (spawnedRoots[i] != null) Destroy(spawnedRoots[i].gameObject);
            }
            spawnedRoots.Clear();

            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + (phase3FrenzyActivated ? 1.15f : 1.40f);
            meleeTimer = Mathf.Max(meleeTimer, phase3FrenzyActivated ? 1.10f : 1.35f);
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    public void TriggerPhase3FrenzyNow()
    {
        if (CurrentPhase != 3 || IsDead || IsStunned) return;
        activeActionCoroutine = StartCoroutine(Phase3FrenzyActivationRoutine());
    }

    /// <summary>
    /// Clímax "Núcleo Instável Crítico" (< 16% HP na Fase 3):
    /// Rugido cinematográfico (0 dano barato!) que desperta o frenesi final (5 Cuspes Ácidos, Tridente 5 pontas, golpes mais ágeis).
    /// </summary>
    private IEnumerator Phase3FrenzyActivationRoutine()
    {
        phase3FrenzyActivated = true;
        isCastingSpell = true;
        BeginDebugAttackTracking("Fase 3: NÚCLEO CRÍTICO!");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = 1.15f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("BattleCry")))
            {
                animator.ResetTrigger("BattleCry");
                animator.SetTrigger("BattleCry");
                animator.Play("BattleCry", 0, 0f);
            }
            else if (animator.HasState(0, Animator.StringToHash("Roar")))
            {
                animator.ResetTrigger("Roar");
                animator.SetTrigger("Roar");
                animator.Play("Roar", 0, 0f);
            }
        }

        try
        {
            EnsurePhase3CoreAura();
            AttachPhase3FrenzyHandAuras();
            if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();
            PlayPowerUpSound();
            SpawnPhase3CombatCallout("FRENESI FINAL!", new Color(1f, 0.25f, 0.55f));

            Vector3 center = ResolveGroundPosition(transform.position, transform.position.y);
            VFXManager.Play(VFXType.ImpactFrame, center + Vector3.up * 1.6f, Quaternion.identity);
            VFXManager.Play(VFXType.CocoonLeavesBurst, center + Vector3.up * 1.4f, Quaternion.identity);
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(center + Vector3.up * 0.12f, 9.5f, new Color(1f, 0.20f, 0.55f, 0.95f), new Color(0.20f, 1f, 0.35f, 0f), 0.55f, 1.2f);
            BossAoEShockwave.TriggerBossExplosion(center, 7.5f, 0, 14.0f);
            TriggerCameraShake(0.45f, 0.28f);

            if (showDebugLog) Debug.Log("🔥 [PHASE 3 — BATTLE CRY] Frenesi Final ativado (<16% HP) com auras nas mãos!");
            yield return StartCoroutine(WaitForAnimatorStateToFinish("BattleCry", 2.35f));
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            isCastingSpell = false;
            activeActionCoroutine = null;
            globalActionCooldownEndTime = Time.time + 0.55f;
            meleeTimer = 0.45f;
            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private void EnsurePhase3CoreAura()
    {
        // Luz forte em cima do Boss removida a pedido do design (mantém iluminação limpa na arena!)
        ClearPhase3CoreAura();
    }

    private void UpdatePhase3CoreAura()
    {
        if (phase3CoreAuraLight != null)
        {
            Destroy(phase3CoreAuraLight.gameObject);
            phase3CoreAuraLight = null;
        }
        if (CurrentPhase != 3 || IsDead)
        {
            ClearPhase3FrenzyHandAuras();
        }
    }

    private void AttachPhase3FrenzyHandAuras()
    {
        ClearPhase3FrenzyHandAuras();
        BossArmStretch armStretch = GetComponent<BossArmStretch>() ?? GetComponentInChildren<BossArmStretch>();
        if (armStretch != null)
        {
            armStretch.FindBones();
            if (armStretch.rightHand != null) phase3FrenzyHandAuraObjs.Add(CreateSingleFrenzyHandAura(armStretch.rightHand, "FrenzyAura_RightHand"));
            if (armStretch.leftHand != null) phase3FrenzyHandAuraObjs.Add(CreateSingleFrenzyHandAura(armStretch.leftHand, "FrenzyAura_LeftHand"));
        }
    }

    private GameObject CreateSingleFrenzyHandAura(Transform handBone, string auraName)
    {
        GameObject go = new GameObject(auraName);
        go.transform.SetParent(handBone, false);
        go.transform.localPosition = Vector3.zero;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.65f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.25f, 1f, 0.38f, 0.90f), new Color(1f, 0.20f, 0.58f, 0.85f));
        main.maxParticles = 45;
        var em = ps.emission;
        em.rateOverTime = 36f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.28f;
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.material = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();
        ps.Play();

        // Sem PointLight nas mãos do Frenesi para evitar estouro de iluminação em cima do Boss!
        return go;
    }

    private void ClearPhase3FrenzyHandAuras()
    {
        for (int i = 0; i < phase3FrenzyHandAuraObjs.Count; i++)
        {
            if (phase3FrenzyHandAuraObjs[i] != null) Destroy(phase3FrenzyHandAuraObjs[i]);
        }
        phase3FrenzyHandAuraObjs.Clear();
    }

    private void ClearPhase3CoreAura()
    {
        if (phase3CoreAuraLight != null)
        {
            Destroy(phase3CoreAuraLight.gameObject);
            phase3CoreAuraLight = null;
        }
        ClearPhase3FrenzyHandAuras();
    }

    private static void CleanupAllArenaAcidPuddles()
    {
        AcidPuddle[] puddles = UnityEngine.Object.FindObjectsByType<AcidPuddle>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < puddles.Length; i++)
        {
            if (puddles[i] != null) Destroy(puddles[i].gameObject);
        }
        AcidPuddle.ResetStaticCounters();
        ToxicSmokeZone.CleanupAll();
    }

    // Anel verde-ácido no chão que marca onde o projétil vai aterrissar.
    private GameObject SpawnAcidIndicator(Vector3 worldPos)
    {
        if (!showGroundTelegraphs) return null;
        GameObject ind = new GameObject("AcidSpitLandingIndicator");
        ind.transform.position = worldPos + Vector3.up * 0.04f;

        LineRenderer lr = ind.AddComponent<LineRenderer>();
        lr.positionCount = 25;
        lr.useWorldSpace = false;
        lr.startWidth = 0.22f;
        lr.endWidth = 0.22f;
        lr.loop = true;
        Material sharedAcidIndMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedAcidIndMat != null) lr.sharedMaterial = sharedAcidIndMat;
        lr.startColor = new Color(0.2f, 1f, 0.1f, 0.9f);
        lr.endColor = new Color(0.6f, 1f, 0.1f, 0.5f);

        float radius = 1.4f;
        for (int i = 0; i < 25; i++)
        {
            float a = (i / 24f) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
        return ind;
    }

    // =====================================================
    // ⚔️ SISTEMA DE COMBOS INTELIGENTES DA IA
    // =====================================================

    [HideInInspector] public bool isExecutingCombo = false;

    /// <summary>
    /// Combo Tático: PRISÃO ESMAGADORA (Trap & Stomp)
    ///  1. Prende o jogador com a prisão de pilares/espinhos (se não houver pilares na cena).
    ///  2. Vira para o centro da prisão e desfere o Stomp na direção do jogador contido.
    /// </summary>
    public bool ExecuteTrapAndStompCombo()
    {
        // Na Fase 1 o Boss está dentro do Casulo (invisível/sem corpo) — não pode dar Stomp físico
        if (!CanInitiateAction || CurrentPhase < 2) return false;
        activeActionCoroutine = StartCoroutine(TrapAndStompComboRoutine());
        return true;
    }

    private IEnumerator TrapAndStompComboRoutine()
    {
        isExecutingCombo = true;
        isCastingSpell = true;

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
        }

        if (showDebugLog) Debug.Log("⚔️ [BOSS COMBO] 🕸️ Iniciando Combo Tático: PRISÃO ESMAGADORA (Trap & Stomp)!");

        try
        {
            BossPhase1_MestreDoSolo mestre = GetComponent<BossPhase1_MestreDoSolo>();

            // Passo 1: Se não houver pilares e houver prefabs configurados, vira para o jogador e conjura os pilares ao redor dele
            if (mestre != null && !mestre.ExistemPilaresNaCena() && (mestre.pilarPrefab != null || mestre.espinhoPrefab != null))
            {
                if (playerTransform != null)
                {
                    Vector3 lookDir = (playerTransform.position - transform.position).normalized;
                    lookDir.y = 0f;
                    if (lookDir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(lookDir);
                }

                if (animator != null)
                {
                    animator.ResetTrigger("bossSwipe");
                    animator.ResetTrigger("bossPunch");
                    animator.ResetTrigger("bossStomp");
                    animator.ResetTrigger("bossJumpAttack");
                    animator.ResetTrigger("Spell");
                    animator.SetTrigger("Spell");
                    animator.Play("SpellGround", 0, 0f);
                }

                bool spawned = mestre.InvocarPrisaoForcado(bypassActionCheck: true);

                // Aguarda os pilares emergirem e prenderem o jogador (duração completa de SpellGround: 1.80s)
                if (spawned)
                {
                    yield return new WaitForSeconds(1.80f);
                }
            }

            if (IsDead || IsStunned) yield break;

            isCastingSpell = false;

            // Passo 2: Vira para o centro da prisão e desfere o Stomp Esmagador!
            if (playerTransform != null)
            {
                Vector3 targetDir = (playerTransform.position - transform.position).normalized;
                targetDir.y = 0f;
                if (targetDir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(targetDir);
            }

            isAttacking = true;

            if (animator != null)
            {
                animator.ResetTrigger("bossStomp");
                animator.SetTrigger("bossStomp");
                animator.Play("STOMP", 0, 0f);
            }

            // Telegrafagem precisa do Stomp (1.40s até o impacto do pé no chão com speed 0.5x)
            float stompWindup = 1.40f;
            float trackingCutoff = 0.45f;
            float elapsedStompWindup = 0f;

            while (elapsedStompWindup < stompWindup)
            {
                if (IsDead || IsStunned) yield break;
                elapsedStompWindup += Time.deltaTime;
                if (elapsedStompWindup <= trackingCutoff)
                {
                    HandleRotationSmooth(turnSmoothSpeed * 1.4f);
                }
                yield return null;
            }

            if (IsDead || IsStunned) yield break;

            // Impacto do Stomp
            AnimEvent_StompImpact();

            // Janela de recuperação do golpe pesado (2.00s restantes da animação STOMP)
            isRecovering = true;
            yield return new WaitForSeconds(2.00f);

            if (showDebugLog) Debug.Log("⚔️ [BOSS COMBO] ✅ Combo Prisão Esmagadora finalizado com sucesso!");
        }
        finally
        {
            isCastingSpell = false;
            isRecovering = false;
            isAttacking = false;
            isExecutingCombo = false;
            activeActionCoroutine = null;

            if (agent != null && agent.enabled && agent.isOnNavMesh && !IsStunned && !IsDead && CanInitiateAction && !OverrideMovement)
                agent.isStopped = false;
        }
    }

    public void EnsureHealthBarUI()
    {
        BossHealthBarUI existingUI = FindFirstObjectByType<BossHealthBarUI>(FindObjectsInactive.Include);
        if (existingUI != null)
        {
            if (!existingUI.gameObject.activeInHierarchy)
            {
                existingUI.gameObject.SetActive(true);
            }
            existingUI.SetBarVisible(true);
            return;
        }

        if (bossHealthBarPrefab == null)
        {
            bossHealthBarPrefab = Resources.Load<GameObject>("BossHealthBar_Canvas")
                            ?? Resources.Load<GameObject>("Canvas-Boss")
                            ?? Resources.Load<GameObject>("UI/BossHealthBar_Canvas");
        }

#if UNITY_EDITOR
        if (bossHealthBarPrefab == null)
        {
            bossHealthBarPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/Boss/Canvas-Boss.prefab");
        }
#endif

        if (bossHealthBarPrefab != null)
        {
            GameObject spawnedUI = Instantiate(bossHealthBarPrefab);
            spawnedUI.name = "Canvas-Boss";
            BossHealthBarUI uiComp = spawnedUI.GetComponentInChildren<BossHealthBarUI>(true);
            if (uiComp != null)
            {
                uiComp.gameObject.SetActive(true);
                uiComp.SetBarVisible(true);
            }
            if (showDebugLog) Debug.Log("[BossController] 🎨 Canvas da Barra de Vida instanciado no mapa!");
        }
    }

    /// <summary>
    /// Inicia a luta com o boss. Chamado pelo BossCombatTrigger.
    /// Transiciona de Idle para Phase1.
    /// </summary>
    public void StartFight()
    {
        if (CurrentState != BossState.Idle) return;

        EnsureHealthBarUI();

        if (showDebugLog) Debug.Log("[BossController] ⚔️ LUTA INICIADA!");

        // Regarante referência ao player
        if (playerTransform == null)
            playerTransform = FindPlayerTransform();

        // Tenta ancorar no NavMesh se estiver solto
        if (agent != null && agent.enabled && !agent.isOnNavMesh)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(transform.position, out UnityEngine.AI.NavMeshHit hit, 10.0f, UnityEngine.AI.NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
            }
        }

        // Libera o NavMeshAgent para se mover
        if (agent != null && agent.isOnNavMesh) agent.isStopped = false;

        // Entra na Fase 1
        TransitionToPhase(1);

        // Notifica todos
        BossEvents.RaiseBossFightStarted();
    }

    [Header("🛡️ Poise & Posture Break System")]
    [Tooltip("Limite máximo da barra de postura/poise do Boss (auto-escalado para >= 24% do maxHealth no Start).")]
    public float maxPoise = 650f;

    [Tooltip("Valor atual da postura/poise do Boss.")]
    public float currentPoise = 650f;

    [Tooltip("Taxa de regeneração de poise por segundo quando o player não ataca.")]
    public float poiseRegenRate = 18f;

    [Tooltip("Segundos sem receber dano antes da barra de postura começar a regenerar.")]
    public float poiseRegenDelay = 4.0f;

    /// <summary>
    /// Progresso da quebra de postura (0.0 = postura intacta, 1.0 = postura quebrada / Stagger!).
    /// </summary>
    public float PoiseBreakProgress => maxPoise > 0.01f ? Mathf.Clamp01(1f - (currentPoise / maxPoise)) : 0f;
    public bool IsPoiseBroken => (CurrentState == BossState.Stunned && isVulnerableCoreExposed);

    [Tooltip("Indica se o núcleo vulnerável está exposto (+50% dano crítico real no DummyHealth).")]
    public bool isVulnerableCoreExposed { get; private set; } = false;

    private float timeSinceLastDamage = 0f;
    private bool isInvulnerableDuringTransition = false;

    /// <summary>
    /// Aplica dano à barra de Poise/Postura do Boss.
    /// Quando a postura quebra, o Boss entra em Stagger com núcleo vulnerável exposto.
    /// </summary>
    public void ApplyPoiseDamage(float poiseDamage)
    {
        if (CurrentState == BossState.Dead || CurrentState == BossState.Stunned || CurrentPhase < 2 || isInvulnerableDuringTransition) return;

        timeSinceLastDamage = Time.time;

        currentPoise -= poiseDamage;

        if (currentPoise <= 0f)
        {
            TriggerPoiseBreak();
        }
    }

    /// <summary>
    /// Executa a Quebra de Postura (Poise Break) com efeito de Slow-Mo (Time-Dilation) e estresse visual.
    /// </summary>
    public void TriggerPoiseBreak(float staggerDuration = 3.2f)
    {
        currentPoise = 0f;
        isVulnerableCoreExposed = true;

        // Dispara Time-Dilation (Slow-Mo de 0.13s a 25% de velocidade) + faíscas + som de quebra
        if (timeDilationCoroutine != null) StopCoroutine(timeDilationCoroutine);
        timeDilationCoroutine = StartCoroutine(TimeDilationRoutine(0.13f, 0.25f));

        VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.4f, Quaternion.identity);
        VFXManager.Play(VFXType.ImpactEyeCandy, transform.position + Vector3.up * 1.4f, Quaternion.identity);
        if (powerUpSound != null) PlaySound(powerUpSound, 0.95f, 0.65f, 0.78f);

        // Tremor de Câmera Intenso de impacto
        TriggerCameraShake(0.45f, 0.30f);

        // Aplica Stagger com núcleo exposto (+50% de dano real) e aura visual evidente
        ApplyStun(staggerDuration);

        Debug.Log($"💥 [POISE BREAK] Postura do Boss QUEBRADA por {staggerDuration:F1}s! Núcleo vulnerável exposto (+50% Dano Crítico)!");
    }

    private void SpawnPoiseBreakAura()
    {
        ClearPoiseBreakAura();
        GameObject aura = new GameObject("Boss_PoiseBreakAura");
        aura.transform.SetParent(transform, false);
        aura.transform.localPosition = Vector3.zero;

        // Luz dourada-ciano pulsante no tronco indicando vulnerabilidade (+50% dano)
        GameObject lightObj = new GameObject("VulnerableCoreLight");
        lightObj.transform.SetParent(aura.transform, false);
        lightObj.transform.localPosition = Vector3.up * 1.6f;
        Light l = lightObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.82f, 0.22f);
        l.intensity = 14f;
        l.range = 8.5f;

        // Anel dourado brilhante no chão ao redor do Boss vulnerável
        GameObject ringObj = new GameObject("VulnerableGroundRing");
        ringObj.transform.SetParent(aura.transform, false);
        ringObj.transform.localPosition = Vector3.up * 0.10f;
        LineRenderer lr = ringObj.AddComponent<LineRenderer>();
        const int segs = 32;
        lr.positionCount = segs;
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.startWidth = 0.24f;
        lr.endWidth = 0.24f;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material sharedGeyserLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedGeyserLineMat != null) lr.sharedMaterial = sharedGeyserLineMat;
        Color gold = new Color(1f, 0.85f, 0.18f, 0.95f);
        lr.startColor = gold;
        lr.endColor = gold;
        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * 2.4f, 0f, Mathf.Sin(a) * 2.4f));
        }

        // Partículas douradas subindo do núcleo quebrado
        ParticleSystem ps = ringObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 3.5f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.18f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.20f), new Color(0.35f, 0.95f, 1f));
        var em = ps.emission;
        em.rateOverTime = 34f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 1.6f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var pr = ringObj.GetComponent<ParticleSystemRenderer>();
        if (pr != null)
        {
            pr.sharedMaterial = ToxicSmokeZone.GetSharedSporeAdditiveMaterial();
        }
        ps.Play();

        poiseBreakAuraObj = aura;
    }

    private void ClearPoiseBreakAura()
    {
        if (poiseBreakAuraObj != null)
        {
            Destroy(poiseBreakAuraObj);
            poiseBreakAuraObj = null;
        }
    }

    private IEnumerator TimeDilationRoutine(float realTimeDuration, float targetTimeScale)
    {
        bool ownedSlowMo = false;
        if (Time.timeScale >= 0.90f)
        {
            ownedSlowMo = true;
            Time.timeScale = targetTimeScale;
            Time.fixedDeltaTime = 0.02f * targetTimeScale;
        }
        yield return new WaitForSecondsRealtime(realTimeDuration);
        if (ownedSlowMo)
        {
            RestoreTimeScaleIfNotPaused();
        }
        timeDilationCoroutine = null;
    }

    /// <summary>
    /// Aplica Stun / Stagger ao Boss.
    /// </summary>
    public void ApplyStun(float duration)
    {
        if (CurrentState == BossState.Dead || CurrentState == BossState.Idle) return;
        if (CurrentState == BossState.Stunned) return; // Não empilha stun

        InterruptActiveCombatActions();

        float stunTime = duration > 0f ? duration : 3.0f;
        if (stunCoroutine != null) StopCoroutine(stunCoroutine);
        stunCoroutine = StartCoroutine(StunRoutine(stunTime));
    }

    /// <summary>
    /// Ativa ou desativa a refração (invisibilidade).
    /// Chamado pelo script do Gabriel ou pela lógica de Fase 2.
    /// </summary>
    public void SetRefraction(bool invisible)
    {
        if (IsInvisible == invisible) return;
        IsInvisible = invisible;
        PlayRefractionSound();

        if (invisible)
        {
            BossTacticalEptinhoUI.TriggerTacticalNotice(BossTacticalEptinhoUI.CalloutType.Phase2RefractionInvisibility);
            if (drippingInstance != null)
            {
                drippingInstance.Play(true);
                if (showDebugLog) Debug.Log("[BossController] 💧 Dripping contínuo ATIVADO (refração ON).");
            }
        }
        else
        {
            if (drippingInstance != null)
            {
                drippingInstance.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                if (showDebugLog) Debug.Log("[BossController] 💧 Dripping contínuo DESATIVADO (refração OFF).");
            }
            toxicBloodTimer = 1.2f;
            lastDripPosition = Vector3.zero;
        }

        BossEvents.RaiseRefractionToggle(invisible);
    }

    // =====================================================
    // TRANSIÇÃO DE FASES
    // =====================================================
    public event Action OnTookDamage;

    private void CheckHealthTransitions()
    {
        if (health.CurrentHealth == lastCheckedHP) return;

        int previousHP = lastCheckedHP;
        lastCheckedHP = health.CurrentHealth;

        // Dispara evento de dano e reduz a barra de Poise/Postura do Boss (PlayHitSound já é disparado por OnDamageTaken)
        if (health.CurrentHealth < previousHP)
        {
            int damageTaken = previousHP - health.CurrentHealth;
            if (CurrentPhase >= 2) ApplyPoiseDamage(damageTaken * 0.75f);
            OnTookDamage?.Invoke();
            if (showDebugLog)
            {
                int p3HP = phaseConfig != null ? Mathf.RoundToInt(phaseConfig.phase3Threshold * health.maxHealth) : -1;
                Debug.Log($"[BossController] HP: {health.CurrentHealth}/{health.maxHealth} ({(float)health.CurrentHealth / health.maxHealth:P0}) | Fase: {CurrentPhase} | Threshold Fase3: {p3HP}");
            }
        }

        if (phaseConfig != null)
        {
            int phase2HP = Mathf.RoundToInt(phaseConfig.phase2Threshold * health.maxHealth);
            int phase3HP = Mathf.RoundToInt(phaseConfig.phase3Threshold * health.maxHealth);

            float phaseHpPercent = 1.0f;

            if (CurrentPhase == 1)
            {
                phaseHpPercent = Mathf.InverseLerp(phase2HP, health.maxHealth, health.CurrentHealth);
            }
            else if (CurrentPhase == 2)
            {
                phaseHpPercent = Mathf.InverseLerp(phase3HP, phase2HP, health.CurrentHealth);
            }
            else if (CurrentPhase == 3)
            {
                phaseHpPercent = Mathf.InverseLerp(0, phase3HP, health.CurrentHealth);
            }

            // Notifica mudança de HP da fase atual (1.0 a 0.0) para a UI
            BossEvents.RaiseBossHealthChanged(phaseHpPercent);

            // Transição para Fase 2 ao quebrar o Casulo
            if (CurrentPhase == 1 && health.CurrentHealth <= phase2HP)
            {
                health.SetHealth(phase2HP);
                lastCheckedHP = phase2HP;
                TransitionToPhase(2);
                return;
            }
            // Transição para Fase 3
            else if (CurrentPhase == 2 && health.CurrentHealth <= phase3HP)
            {
                health.SetHealth(phase3HP);
                lastCheckedHP = phase3HP;
                if (IsInvisible) SetRefraction(false);
                TransitionToPhase(3);
                return;
            }
        }
    }

    /// <summary>
    /// Força a transição imediata para a fase especificada (1, 2 ou 3).
    /// </summary>
    public void ForcePhase(int targetPhase)
    {
        if (targetPhase < 1 || targetPhase > 3) return;
        if (showDebugLog) Debug.Log($"[BossController] ⚡ Forçando transição para FASE {targetPhase}");
        TransitionToPhase(targetPhase);
    }

#if UNITY_EDITOR
    /// <summary>
    /// Atalho de playtest no Editor (F6 = Fase 2, F7 = Fase 3):
    /// inicia a luta se necessário, remove o Casulo/Orbes da Fase 1, ajusta o HP exato da fase e inicia imediatamente.
    /// </summary>
    public void DebugSkipToPhase(int targetPhase)
    {
        if (targetPhase < 2 || targetPhase > 3 || CurrentState == BossState.Dead) return;

        if (CurrentState == BossState.Idle)
        {
            StartFight();
        }

        // Limpa qualquer Casulo e Orbes remanescentes da Fase 1
        CristalCasulo[] casulos = UnityEngine.Object.FindObjectsByType<CristalCasulo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < casulos.Length; i++)
        {
            if (casulos[i] != null)
            {
                casulos[i].DestruirEscudoGeocinese();
                Destroy(casulos[i].gameObject);
            }
        }

        if (health != null)
        {
            float threshold = targetPhase == 2
                ? (phaseConfig != null ? phaseConfig.phase2Threshold : 0.70f)
                : (phaseConfig != null ? phaseConfig.phase3Threshold : 0.35f);
            int targetHP = Mathf.Max(1, Mathf.RoundToInt(health.maxHealth * threshold));
            health.SetHealth(targetHP);
            lastCheckedHP = targetHP;
        }

        if (IsInvisible) SetRefraction(false);
        Debug.Log($"⚡ [BOSS PLAYTEST] Pulando direto para a FASE {targetPhase}!");
        TransitionToPhase(targetPhase);
    }
#endif

    private void TransitionToPhase(int newPhase)
    {
        if (showDebugLog) Debug.Log($"[BossController] 🔄 FASE {CurrentPhase} → FASE {newPhase} (HP: {HealthPercent:P0})");

        // Cancela ações antigas em andamento (ataques, saltos, combos, refração) para evitar travamento ou sobreposição
        BossPhase2_Refraction activeRefraction = GetComponent<BossPhase2_Refraction>();
        if (activeRefraction != null && activeRefraction.IsRefracting)
        {
            activeRefraction.CancelRefraction(wasBroken: false);
        }
        isInRefractionSequence = false;
        recentAttackHistory.Clear();

        InterruptActiveCombatActions();
        if (transitionInvulnCoroutine != null)
        {
            StopCoroutine(transitionInvulnCoroutine);
            transitionInvulnCoroutine = null;
        }
        if (powerUpCoroutine != null)
        {
            StopCoroutine(powerUpCoroutine);
            powerUpCoroutine = null;
            RestoreTimeScaleIfNotPaused();
        }

        // Sai do stun se estiver stunado durante transição
        if (CurrentState == BossState.Stunned && stunCoroutine != null)
        {
            StopCoroutine(stunCoroutine);
            stunCoroutine = null;
        }
        isVulnerableCoreExposed = false;
        currentPoise = maxPoise;

        CurrentPhase = newPhase;

        switch (newPhase)
        {
            case 1:
                CurrentState = BossState.Phase1;
                transitionInvulnCoroutine = StartCoroutine(PhaseTransitionInvulnerabilityRoutine(1.0f));
                if (visualPhase2 != null) visualPhase2.SetActive(true);
                if (visualPhase3 != null) visualPhase3.SetActive(false);
                break;
            case 2:
                CurrentState = BossState.Phase2;
                phase2SpellCooldownEndTime = Time.time + 5.0f;
                meleeTimer = 0.6f;
                globalActionCooldownEndTime = Time.time + 0.4f;
                PlayPhase1To2Sound();
                if (visualPhase2 != null) visualPhase2.SetActive(true);
                if (visualPhase3 != null) visualPhase3.SetActive(false);
                RebindVisualRigReferences(visualPhase2);
                TriggerCameraShake(0.5f, 0.20f);
                StartCoroutine(CocoonShatterLightPulseRoutine());
                // Empurrão gentil (0 dano) ao sair do Casulo para iniciar o duelo em média distância
                BossAoEShockwave.TriggerBossExplosion(transform.position, 6.0f, 0, 13.0f);
                TriggerPowerUP(2.2f);
                break;
            case 3:
                CurrentState = BossState.Phase3;
                PlayPhase2To3Sound();
                StartCoroutine(Phase3EclosionRoutine());
                break;
        }

        // Garante que o agent está posicionado no NavMesh e respeita travas de congelamento
        if (agent != null)
        {
            agent.enabled = true;
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
            }
            if (agent.isOnNavMesh && CanInitiateAction && !OverrideMovement && newPhase == 1) agent.isStopped = false;
        }

        // Notifica todos os sistemas
        BossEvents.RaisePhaseChanged(newPhase);
    }

    /// <summary>
    /// Cutscene de Eclosão da Fase 3:
    ///  • Transição INSTANTÂNEA direta para a Fase 3 (sem tocar animação de PowerUp).
    ///  • Troca imediata de malhas e Animator Controller para a Fase 3.
    ///  • Efeito visual de clímax: Flash esmeralda + Explosão de folhas + Shockwave.
    /// </summary>
    public IEnumerator Phase3EclosionRoutine()
    {
        isInvulnerableDuringTransition = true;
        if (health != null) health.isInvulnerable = true;

        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }

        if (showDebugLog) Debug.Log("🌱 [PHASE 3 ECLOSION] Transição direta para Fase 3 (sem PowerUp)...");

        // 1. CLÍMAX VISUAL INSTANTÂNEO
        TriggerHitstop(0.08f);
        VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.5f, Quaternion.identity);
        VFXManager.Play(VFXType.CocoonLeavesBurst, transform.position + Vector3.up * 1.5f, Quaternion.identity);
        TriggerCameraShake(0.5f, 0.25f);

        // Onda de choque explosiva de 8.5m com empurrão limpo (0 de dano barato na cutscene!)
        BossAoEShockwave.TriggerBossExplosion(transform.position, 8.5f, 0, 15.0f);

        // Pulso de luz intensa na arena
        GameObject flashLightObj = new GameObject("Phase3_Eclosion_Flash");
        flashLightObj.transform.position = transform.position + Vector3.up * 2.0f;
        Light flashLight = flashLightObj.AddComponent<Light>();
        flashLight.color = new Color(0.20f, 1.00f, 0.40f); // Verde esmeralda / neon
        flashLight.intensity = 40f;
        flashLight.range = 35f;

        // 2. TROCA DE MALHAS & ANIMATOR + ROAR CINEMATOGRÁFICO
        if (visualPhase2 != null) visualPhase2.SetActive(false);
        if (visualPhase3 != null) visualPhase3.SetActive(true);

        Animator p3Anim = visualPhase3 != null ? visualPhase3.GetComponentInChildren<Animator>(true) : null;
        if (p3Anim != null)
        {
            animator = p3Anim;
            animator.applyRootMotion = false; // Evita deslizar pés no chão na Fase 3
            if (phase3AnimatorController != null)
            {
                animator.runtimeAnimatorController = phase3AnimatorController;
            }
            if (animator.GetComponent<BossAnimationEvents>() == null)
            {
                animator.gameObject.AddComponent<BossAnimationEvents>();
            }
            animator.speed = 1.0f;
            animator.ResetTrigger("Roar");
            animator.ResetTrigger("bossLowAttack");
            animator.ResetTrigger("bossUpAttack");
            animator.ResetTrigger("AcidSpit");
            animator.ResetTrigger("ThornVolley");
            if (animator.HasState(0, Animator.StringToHash("Roar")))
            {
                animator.SetTrigger("Roar");
                animator.Play("Roar", 0, 0f);
            }
            else
            {
                animator.Play("Idle", 0, 0f);
            }
        }

        // Vincula o estiramento de braços e as hitboxes de mão/coluna aos ossos exclusivos do modelo da Fase 3
        RebindVisualRigReferences(visualPhase3);
        var armStretch = GetComponent<BossArmStretch>() ?? GetComponentInChildren<BossArmStretch>();
        if (armStretch != null && visualPhase3 != null)
        {
            armStretch.FindBones(visualPhase3);
        }

        // Fade out da luz + rugido de apresentação da Flor Tóxica (1.25s total)
        if (bossAudio != null) bossAudio.PlayRoarOrPhaseTransition();
        float elapsed = 0f;
        float roarDur = 1.25f;
        while (elapsed < roarDur)
        {
            elapsed += Time.deltaTime;
            if (flashLight != null) flashLight.intensity = Mathf.Lerp(40f, 0f, Mathf.Clamp01(elapsed / 0.65f));
            yield return null;
        }
        if (flashLightObj != null) Destroy(flashLightObj);

        // 3. Retomada de combate na Fase 3 com timers limpos e aura bioluminescente ativa!
        phase3FrenzyActivated = false;
        acidSpitTimer = 2.8f;
        phase3ThornTimer = 1.6f;
        phase3SporeCooldownEndTime = Time.time + 4.5f;
        phase3LungeCooldownEndTime = Time.time + 3.5f;
        phase3RootsCooldownEndTime = Time.time + 5.5f;
        meleeTimer = 0.8f;
        globalActionCooldownEndTime = Time.time + 0.5f;
        recentAttackHistory.Clear();
        EnsurePhase3CoreAura();

        if (health != null) health.isInvulnerable = false;
        isInvulnerableDuringTransition = false;

        if (agent != null && agent.isOnNavMesh && CanInitiateAction && !OverrideMovement)
        {
            agent.isStopped = false;
        }

        if (showDebugLog) Debug.Log("🌺 [PHASE 3 ECLOSION] Boss Flor rugiu e entrou em combate!");
    }

    private IEnumerator PhaseTransitionInvulnerabilityRoutine(float duration)
    {
        isInvulnerableDuringTransition = true;
        if (health != null) health.isInvulnerable = true;

        yield return new WaitForSeconds(duration);

        if (health != null) health.isInvulnerable = false;
        isInvulnerableDuringTransition = false;
    }

    private IEnumerator CocoonShatterLightPulseRoutine()
    {
        // 🍃 Dispara a explosão de folhas Hit Leaves A e o Impact Frame na transição para a Fase 2
        VFXManager.Play(VFXType.CocoonLeavesBurst, transform.position + Vector3.up * 1.5f, Quaternion.identity);
        VFXManager.Play(VFXType.ImpactFrame, transform.position + Vector3.up * 1.5f, Quaternion.identity);

        GameObject flashLightObj = new GameObject("Phase2_Cocoon_Shatter_Flash");
        flashLightObj.transform.position = transform.position + Vector3.up * 2.0f;

        Light flashLight = flashLightObj.AddComponent<Light>();
        flashLight.color = new Color(0.95f, 0.30f, 1.00f);
        flashLight.intensity = 35f;
        flashLight.range = 30f;

        float elapsed = 0f;
        float duration = 0.85f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;

            if (flashLight != null)
            {
                flashLight.intensity = Mathf.Lerp(35f, 0f, t * t);
                flashLight.range = Mathf.Lerp(15f, 40f, t);
            }

            yield return null;
        }

        Destroy(flashLightObj);
    }

    // =====================================================
    // COMBATE
    // =====================================================

    // Um ataque leve pode acelerar o golpe seguinte. Os finalizadores sempre deixam uma abertura.
    private void SetAttackRecovery(float fullDelay, bool canChain)
    {
        bool fast = canChain && Time.time >= nextFastRecoveryTime && !OverrideMovement && !IsStunned && !IsDead;
        float delay = fast ? (phase3FrenzyActivated ? 0.45f : 0.62f) : fullDelay;
        if (fast) nextFastRecoveryTime = Time.time + 6f;
        else punishWindowEndTime = Time.time + Mathf.Min(0.85f, delay);
        meleeTimer = delay;
        globalActionCooldownEndTime = Time.time + delay;
    }

    // Fixar o alvo antes do aviso para que o jogador possa escapar mudando de rumo.
    private Vector3 PredictGroundTarget(float seconds, float maxLead)
    {
        Vector3 pos = playerTransform.position;
        Rigidbody body = playerTransform.GetComponentInParent<Rigidbody>();
        if (body == null) return ResolveGroundPosition(pos, pos.y);

        Vector3 velocity = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
        Vector3 lead = Vector3.ClampMagnitude(velocity * seconds, maxLead);
        if (lead.sqrMagnitude > 0.01f && NavMesh.SamplePosition(pos, out NavMeshHit origin, 1.5f, NavMesh.AllAreas)
            && !NavMesh.Raycast(origin.position, origin.position + lead, out _, NavMesh.AllAreas))
            return ResolveGroundPosition(origin.position + lead, pos.y);
        return ResolveGroundPosition(pos, pos.y);
    }

    // Sinal positivo = contorno no sentido do eixo direito do boss olhando para o jogador.
    // Um dash isolado não basta. Inverter o sentido zera a leitura anterior.
    private static float ObserveOrbit(float memory, float lateral, float speed, float dt)
    {
        if (speed > 12f || Mathf.Abs(lateral) < Mathf.Max(2f, speed * 0.7f))
            return Mathf.MoveTowards(memory, 0f, 3f * dt);

        if (memory * lateral < 0f) memory = 0f;
        return Mathf.Clamp(memory + Mathf.Sign(lateral) * dt, -1.5f, 1.5f);
    }

    private bool TryCounterOrbit(float distance)
    {
        if (Mathf.Abs(orbitTime) < 1.2f || distance < 4f || distance > 16f) return false;
        float side = Mathf.Sign(orbitTime);
        if (CurrentPhase == 2 && enableSharpBlurTeleport && Time.time >= nextTeleportAllowedTime
            && !recentAttackHistory.Contains("P2_Teleport") && !WasRecentlyUsed("P2_Spin360"))
        {
            nextTeleportAllowedTime = Time.time + Mathf.Max(3.5f, teleportCooldown);
            RecordAttackChoice("P2_Teleport");
            activeActionCoroutine = StartCoroutine(SharpBlurTeleportRoutine(side));
        }
        else if (CurrentPhase == 3 && Time.time >= phase3BreathCooldownEndTime
            && !recentAttackHistory.Contains("P3_Breath"))
        {
            RecordAttackChoice("P3_Breath");
            activeActionCoroutine = StartCoroutine(Phase3AcidBreathSweepRoutine(side));
        }
        else return false;

        orbitTime = farRangeStayTimer = 0f;
        return true;
    }

    private void HandleCombatUpdate()
    {
        bool trackPlayer = playerTransform != null && CurrentPhase != 1 && !IsInvisible && !isInRefractionSequence;
        float distToPlayer = trackPlayer
            ? Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up).magnitude
            : 0f;

        // Medir a distância enquanto o ataque continua, sem interromper a animação.
        if (trackPlayer && !isInvulnerableDuringTransition && !isTeleporting && !phase3IsChannelingBurrow)
        {
            float dt = Time.deltaTime;
            closeRangeStayTimer = Mathf.Clamp(closeRangeStayTimer + (distToPlayer <= 4.2f ? dt : -2f * dt), 0f, 4f);
            farRangeStayTimer = Mathf.Clamp(farRangeStayTimer + (distToPlayer >= 8.5f ? dt : -2f * dt), 0f, 4f);
            if (trackedPlayerBody == null) trackedPlayerBody = playerTransform.GetComponentInParent<Rigidbody>();
            Vector3 velocity = trackedPlayerBody != null
                ? Vector3.ProjectOnPlane(trackedPlayerBody.linearVelocity, Vector3.up) : Vector3.zero;
            Vector3 tangent = Vector3.Cross(Vector3.up, playerTransform.position - transform.position).normalized;
            orbitTime = ObserveOrbit(orbitTime, Vector3.Dot(velocity, tangent), velocity.magnitude, dt);
        }
        else orbitTime = 0f;

        if (!CanInitiateAction || OverrideMovement)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }

            // No modo Sandbox (OverrideMovement), permite continuar encarando o player para testes de animação
            if (OverrideMovement && alwaysFacePlayerInSandbox && !IsDead)
            {
                HandleRotation();
            }
            return;
        }
        if (!trackPlayer) return;

        // Orientação suave sem disputar com o NavMeshAgent: quando perto ou parado, giramos manualmente; longe andando, o agente guia o caminho!
        bool manualFacing = distToPlayer <= 6.5f || agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isStopped;
        if (manualFacing)
        {
            HandleRotation();
        }

        // === DIRETOR DE COMBATE UNIFICADO POR ZONAS DE DISTÂNCIA ===
        if (meleeTimer <= 0f && !IsOnGlobalActionCooldown)
        {
            bool startedAction = CurrentPhase == 2
                ? TryExecutePhase2DirectorAction(distToPlayer)
                : TryExecutePhase3DirectorAction(distToPlayer);

            if (startedAction) return;
        }

        // Durante a janela de abertura entre ataques, para calmamente perto do player sem ficar empurrando
        if (distToPlayer <= 2.75f && agent != null && agent.enabled && agent.isOnNavMesh)
        {
            isSprinting = false;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            return;
        }

        // Locomoção limpa: Sprint removido! O Boss sempre caminha (Walk) com presença pesada e usa Teleporte/Salto/Rajada à distância!
        isSprinting = false;
        float speed = GetEffectiveMoveSpeed(false);

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.updateRotation = !manualFacing;
            agent.speed = speed;
            agent.acceleration = isSprinting ? 22f : 14f;
            agent.radius = 0.45f;
            agent.isStopped = false;
            agent.SetDestination(playerTransform.position);
            agent.stoppingDistance = 1.6f;
            return;
        }

        // Fallback sem NavMesh baked
        Vector3 target = playerTransform.position;
        target.y = transform.position.y;
        if (distToPlayer > 1.6f)
        {
            transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
            Vector3 lookDir = target - transform.position;
            if (lookDir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(lookDir);
        }
    }

    /// <summary>
    /// Diretor da Fase 2 (Caçador Prismático):
    /// Perto (<= 4.2m): Combo Rítmico 1-2 (Swipe -> Punch), Giro Cristalino 360° ou Espinhos.
    /// Média (4.2m - 9.0m): Teleporte SharpBlur -> Golpe, Pisão Cristalino rápido (5.0m+), Espinhos (3 variações) ou Rajada de Cristais.
    /// Longe (> 9.0m): Teleporte SharpBlur, Salto Esmagador (JumpAttack), Rajada de Cristais à longa distância ou Stun anti-kiting.
    /// </summary>
    private bool TryExecutePhase2DirectorAction(float distToPlayer)
    {
        if (TryCounterOrbit(distToPlayer)) return true;
        bool canCastGeometric = Time.time >= phase2SpellCooldownEndTime;
        bool canTeleport = enableSharpBlurTeleport && Time.time >= nextTeleportAllowedTime;

        if (distToPlayer >= 8.5f && farRangeStayTimer >= 2.4f)
        {
            farRangeStayTimer = 0f;
            if (Time.time >= phase2SpikeLineCooldownEndTime && !recentAttackHistory.Contains("P2_SpikeLine"))
            {
                phase2SpikeLineCooldownEndTime = Time.time + 14f;
                RecordAttackChoice("P2_SpikeLine");
                PerformBossSpikeLine();
                return true;
            }
            if (canTeleport && !recentAttackHistory.Contains("P2_Teleport"))
            {
                nextTeleportAllowedTime = Time.time + Mathf.Max(3.5f, teleportCooldown);
                RecordAttackChoice("P2_Teleport");
                activeActionCoroutine = StartCoroutine(SharpBlurTeleportRoutine());
                return true;
            }
        }

        // ZONA 1 — PERTO (<= 5.2m graças aos braços elásticos da Fase 2!): Pés plantados em Combo 1-2 ou Giro 360°!
        if (distToPlayer <= 5.2f)
        {
            if (closeRangeStayTimer >= 2.2f && !WasRecentlyUsed("P2_Spin360"))
            {
                closeRangeStayTimer = 0f;
                RecordAttackChoice("P2_Spin360");
                activeActionCoroutine = StartCoroutine(BossSpin360Routine());
                return true;
            }

            float rClose = UnityEngine.Random.value;
            if (!WasRecentlyUsed("P2_Spin360") && (rClose < 0.38f || WasRecentlyUsed("P2_Combo12")))
            {
                RecordAttackChoice("P2_Spin360");
                activeActionCoroutine = StartCoroutine(BossSpin360Routine());
                return true;
            }
            if (canCastGeometric && !WasRecentlyUsed("P2_Geometric") && rClose < 0.56f)
            {
                RecordAttackChoice("P2_Geometric");
                PerformBossSpellWide();
                return true;
            }

            RecordAttackChoice("P2_Combo12");
            activeActionCoroutine = StartCoroutine(Phase2ComboRoutine());
            return true;
        }

        // ZONA 2 — MÉDIA (5.2m - 9.2m): Puxão Elástico (Grab -> Combo!), Teleporte SharpBlur, Stomp amplo, Rajada ou Espinhos!
        if (distToPlayer <= 9.2f)
        {
            if (distToPlayer >= 6.2f && Time.time >= phase2PullCooldownEndTime && !WasRecentlyUsed("P2_ElasticPull") && UnityEngine.Random.value < 0.28f)
            {
                phase2PullCooldownEndTime = Time.time + 11.5f;
                RecordAttackChoice("P2_ElasticPull");
                activeActionCoroutine = StartCoroutine(BossElasticPullRoutine());
                return true;
            }

            if (canTeleport && distToPlayer >= 5.2f && !WasRecentlyUsed("P2_Teleport") && UnityEngine.Random.value < 0.42f)
            {
                nextTeleportAllowedTime = Time.time + Mathf.Max(3.5f, teleportCooldown);
                RecordAttackChoice("P2_Teleport");
                activeActionCoroutine = StartCoroutine(SharpBlurTeleportRoutine());
                return true;
            }

            float roll = UnityEngine.Random.value;
            if (distToPlayer >= 5.0f && !WasRecentlyUsed("P2_Stomp") && roll < 0.34f)
            {
                RecordAttackChoice("P2_Stomp");
                activeActionCoroutine = StartCoroutine(PerformMeleeAttack("bossStomp"));
                return true;
            }
            if (!WasRecentlyUsed("P2_Barrage") && roll < 0.62f)
            {
                RecordAttackChoice("P2_Barrage");
                activeActionCoroutine = StartCoroutine(BossCrystalBarrageRoutine());
                return true;
            }
            if (canCastGeometric && !WasRecentlyUsed("P2_Geometric") && roll < 0.86f)
            {
                RecordAttackChoice("P2_Geometric");
                PerformBossSpellWide();
                return true;
            }

            // Corre/anda para fechar distância com ritmo!
            meleeTimer = 0.40f;
            return false;
        }

        // ZONA 3 — LONGE (> 9.2m): Sem Sprint! Encurta distância (Puxão Elástico, SharpBlur, JumpAttack), pressiona ou pune kiting com Linha Rápida de Espinhos!
        // Puxão Elástico anti-fuga (usa o range calibrado grabRange!): estica o braço e arrasta o player de volta para perto!
        float maxAiPullRange = Mathf.Clamp(grabRange - 1.5f, 10.0f, 22.5f);
        if (distToPlayer <= maxAiPullRange && Time.time >= phase2PullCooldownEndTime && !WasRecentlyUsed("P2_ElasticPull") && UnityEngine.Random.value < 0.26f)
        {
            phase2PullCooldownEndTime = Time.time + 11.5f;
            RecordAttackChoice("P2_ElasticPull");
            activeActionCoroutine = StartCoroutine(BossElasticPullRoutine());
            return true;
        }

        // Ataque raro e quase instantâneo de Linha Reta de Espinhos para punir quem foge muito longe!
        if (distToPlayer >= 9.5f && Time.time >= phase2SpikeLineCooldownEndTime && !WasRecentlyUsed("P2_SpikeLine") && UnityEngine.Random.value < 0.18f)
        {
            phase2SpikeLineCooldownEndTime = Time.time + 14.0f;
            RecordAttackChoice("P2_SpikeLine");
            activeActionCoroutine = StartCoroutine(BossSpikeLineRoutine());
            return true;
        }

        if (canTeleport && !WasRecentlyUsed("P2_Teleport") && UnityEngine.Random.value < 0.45f)
        {
            nextTeleportAllowedTime = Time.time + Mathf.Max(3.5f, teleportCooldown);
            RecordAttackChoice("P2_Teleport");
            activeActionCoroutine = StartCoroutine(SharpBlurTeleportRoutine());
            return true;
        }

        float rFar = UnityEngine.Random.value;
        if (!WasRecentlyUsed("P2_Jump") && rFar < 0.42f)
        {
            RecordAttackChoice("P2_Jump");
            activeActionCoroutine = StartCoroutine(PerformMeleeAttack("bossJumpAttack"));
            return true;
        }
        if (!WasRecentlyUsed("P2_Barrage") && rFar < 0.76f)
        {
            RecordAttackChoice("P2_Barrage");
            activeActionCoroutine = StartCoroutine(BossCrystalBarrageRoutine());
            return true;
        }
        if (!WasRecentlyUsed("P2_SkyStun"))
        {
            farRangeStayTimer = 0f;
            RecordAttackChoice("P2_SkyStun");
            PerformGolemStunCast(stunRadius: 4.5f, stunDuration: 1.8f, telegraphTime: 0.80f);
            return true;
        }

        meleeTimer = 0.35f;
        return false;
    }

    /// <summary>
    /// Diretor da Fase 3 (Nelumbo — Pântano das Raízes Químicas / Bioma 2 do GDD):
    /// • Abaixo de 16% HP: desperta Frenesi Final com BattleCry!
    /// • Perto (<= 6.0m): Combo Elástico, Low, Uppercut, Sopro Ácido (18.5m) ou Burrow Surpresa.
    /// • Média (6.0m - 12.0m): Raio de Essência (raro!), Prisão de Cipós (Bioma 2), Raízes em Área (5 ondas),
    ///   Burrow Surpresa, Bomba de Miasma (5m), Sopro Ácido (18.5m), Raízes em Tridente, Cuspe Ácido 2.0 ou Taunt.
    /// • Longe (> 12.0m): Raio de Essência (raro!), Burrow Surpresa, Prisão de Cipós, Raízes em Área,
    ///   Sopro Ácido (18.5m), Bomba de Miasma, Bote Tóxica, Raízes em Tridente ou Cuspe Ácido!
    /// </summary>
    private bool TryExecutePhase3DirectorAction(float distToPlayer)
    {
        // CLÍMAX < 16% HP: ativa o Frenesi Final com BattleCry (1x por luta)
        if (!phase3FrenzyActivated && HealthPercent <= 0.16f && HealthPercent > 0f)
        {
            TriggerPhase3FrenzyNow();
            return true;
        }

        if (TryCounterOrbit(distToPlayer)) return true;
        if (distToPlayer >= 8.5f && farRangeStayTimer >= 2.4f)
        {
            farRangeStayTimer = 0f;
            if (Time.time >= phase3LungeCooldownEndTime && !recentAttackHistory.Contains("P3_Lunge"))
            {
                RecordAttackChoice("P3_Lunge");
                PerformPhase3VineLunge();
                return true;
            }
            if (Time.time >= phase3ChasingRootsCooldownEndTime && !recentAttackHistory.Contains("P3_ChasingRoots"))
            {
                RecordAttackChoice("P3_ChasingRoots");
                PerformPhase3ChasingRootsAoE();
                return true;
            }
        }

        // ZONA 1 — PERTO (<= 6.0m)
        if (distToPlayer <= 6.0f)
        {
            // Bote Tático (Shunpo Anime — pode ativar de QUALQUER distância, inclusive colado para desnortear!)
            if (Time.time >= phase3LungeCooldownEndTime && !WasRecentlyUsed("P3_Lunge") && UnityEngine.Random.value < 0.22f)
            {
                RecordAttackChoice("P3_Lunge");
                PerformPhase3VineLunge();
                return true;
            }

            // Se o player ficar colado muito tempo, Boss submerge em Burrow Surpresa ou varre com Sopro Ácido!
            if (closeRangeStayTimer >= 2.4f && Time.time >= phase3BurrowCooldownEndTime && !WasRecentlyUsed("P3_Burrow"))
            {
                closeRangeStayTimer = 0f;
                RecordAttackChoice("P3_Burrow");
                PerformPhase3BurrowAmbush();
                return true;
            }

            if (Time.time >= phase3BreathCooldownEndTime && !WasRecentlyUsed("P3_Breath") && UnityEngine.Random.value < 0.24f)
            {
                RecordAttackChoice("P3_Breath");
                PerformPhase3AcidBreathSweep();
                return true;
            }

            float roll = UnityEngine.Random.value;
            if ((roll < 0.52f || WasRecentlyUsed("P3_UpSolo")) && !WasRecentlyUsed("P3_ElasticCombo"))
            {
                RecordAttackChoice("P3_ElasticCombo");
                activeActionCoroutine = StartCoroutine(Phase3ElasticComboRoutine());
                return true;
            }
            if (roll < 0.78f && !WasRecentlyUsed("P3_LowSolo"))
            {
                RecordAttackChoice("P3_LowSolo");
                activeActionCoroutine = StartCoroutine(Phase3LowAttackSoloRoutine());
                return true;
            }
            RecordAttackChoice("P3_UpSolo");
            activeActionCoroutine = StartCoroutine(Phase3UppercutSoloRoutine());
            return true;
        }

        // ZONA 2 — MÉDIA (6.0m - 12.0m)
        if (distToPlayer <= 12.0f)
        {
            // ATAQUE RARO: Raio de Essência Planetária (Kamehameha Amarelo sem limites!)
            if (Time.time >= phase3EssenceBeamCooldownEndTime && !WasRecentlyUsed("P3_EssenceBeam") && UnityEngine.Random.value < 0.14f)
            {
                RecordAttackChoice("P3_EssenceBeam");
                PerformPhase3EssenceBeam();
                return true;
            }

            // Taunt orgânico raro (abre janela de punição se o player atacar, ou enfurece o Boss!)
            if (Time.time >= phase3TauntCooldownEndTime && phase3TauntEnrageCharges <= 0 && !WasRecentlyUsed("P3_Taunt") && UnityEngine.Random.value < 0.12f)
            {
                RecordAttackChoice("P3_Taunt");
                PerformPhase3Taunt();
                return true;
            }

            // Bote Tático (Shunpo Anime — teletransporte de qualquer distância com múltiplos saltos!)
            if (Time.time >= phase3LungeCooldownEndTime && !WasRecentlyUsed("P3_Lunge") && UnityEngine.Random.value < 0.26f)
            {
                RecordAttackChoice("P3_Lunge");
                PerformPhase3VineLunge();
                return true;
            }

            // Prisão de Cipós Químicos (Bioma 2 — gaiola com brecha + colapso!)
            if (Time.time >= phase3VineCageCooldownEndTime && !WasRecentlyUsed("P3_VineCage") && UnityEngine.Random.value < 0.26f)
            {
                RecordAttackChoice("P3_VineCage");
                PerformPhase3VineCage();
                return true;
            }

            // Burrow Subterrâneo Surpresa (Crouching lento -> sumiço -> Salto +3.9m + Pulso!)
            if (Time.time >= phase3BurrowCooldownEndTime && !WasRecentlyUsed("P3_Burrow") && UnityEngine.Random.value < 0.26f)
            {
                RecordAttackChoice("P3_Burrow");
                PerformPhase3BurrowAmbush();
                return true;
            }

            // Raízes Perseguidoras em Área (5 ondas bem espaçadas!)
            if (Time.time >= phase3ChasingRootsCooldownEndTime && !WasRecentlyUsed("P3_ChasingRoots") && UnityEngine.Random.value < 0.30f)
            {
                RecordAttackChoice("P3_ChasingRoots");
                PerformPhase3ChasingRootsAoE();
                return true;
            }

            // Sopro Ácido em Varredura (alcance longo 18.5m!)
            if (Time.time >= phase3BreathCooldownEndTime && !WasRecentlyUsed("P3_Breath") && UnityEngine.Random.value < 0.32f)
            {
                RecordAttackChoice("P3_Breath");
                PerformPhase3AcidBreathSweep();
                return true;
            }

            // Bomba de Miasma (nuvens 5m!)
            if (Time.time >= phase3SmokeCooldownEndTime && ToxicSmokeZone.ActiveCount < 4 && !WasRecentlyUsed("P3_Smoke") && UnityEngine.Random.value < 0.32f)
            {
                RecordAttackChoice("P3_Smoke");
                PerformPhase3SmokeBarrage();
                return true;
            }

            if (distToPlayer <= p3UpHitRange - 0.5f && !WasRecentlyUsed("P3_UpSolo") && UnityEngine.Random.value < 0.28f)
            {
                RecordAttackChoice("P3_UpSolo");
                activeActionCoroutine = StartCoroutine(Phase3UppercutSoloRoutine());
                return true;
            }
            if (Time.time >= phase3RootsCooldownEndTime && !WasRecentlyUsed("P3_Roots") && UnityEngine.Random.value < 0.30f)
            {
                RecordAttackChoice("P3_Roots");
                PerformPhase3ToxicRoots();
                return true;
            }
            if (acidSpitTimer <= 0f && !WasRecentlyUsed("P3_Acid"))
            {
                RecordAttackChoice("P3_Acid");
                if (nextAcidSpitIsBurst) PerformPhase3AcidBurst();
                else PerformAcidSpit();
                nextAcidSpitIsBurst = !nextAcidSpitIsBurst;
                return true;
            }
            if (Time.time >= phase3LungeCooldownEndTime && !WasRecentlyUsed("P3_Lunge"))
            {
                RecordAttackChoice("P3_Lunge");
                PerformPhase3VineLunge();
                return true;
            }

            meleeTimer = 0.45f;
            return false;
        }

        // ZONA 3 — LONGE (> 12.0m): Raio Raro, Burrow Surpresa, Prisão de Cipós, Raízes em Área, Sopro Longo, Bomba Miasma, Bote, Tridente ou Cuspe!
        if (Time.time >= phase3EssenceBeamCooldownEndTime && !WasRecentlyUsed("P3_EssenceBeam") && UnityEngine.Random.value < 0.16f)
        {
            RecordAttackChoice("P3_EssenceBeam");
            PerformPhase3EssenceBeam();
            return true;
        }
        if (Time.time >= phase3BurrowCooldownEndTime && !WasRecentlyUsed("P3_Burrow") && UnityEngine.Random.value < 0.32f)
        {
            RecordAttackChoice("P3_Burrow");
            PerformPhase3BurrowAmbush();
            return true;
        }
        if (Time.time >= phase3VineCageCooldownEndTime && !WasRecentlyUsed("P3_VineCage") && UnityEngine.Random.value < 0.32f)
        {
            RecordAttackChoice("P3_VineCage");
            PerformPhase3VineCage();
            return true;
        }
        if (Time.time >= phase3ChasingRootsCooldownEndTime && !WasRecentlyUsed("P3_ChasingRoots") && UnityEngine.Random.value < 0.36f)
        {
            RecordAttackChoice("P3_ChasingRoots");
            PerformPhase3ChasingRootsAoE();
            return true;
        }
        if (distToPlayer <= 17.5f && Time.time >= phase3BreathCooldownEndTime && !WasRecentlyUsed("P3_Breath") && UnityEngine.Random.value < 0.32f)
        {
            RecordAttackChoice("P3_Breath");
            PerformPhase3AcidBreathSweep();
            return true;
        }
        if (Time.time >= phase3SmokeCooldownEndTime && ToxicSmokeZone.ActiveCount < 4 && !WasRecentlyUsed("P3_Smoke") && UnityEngine.Random.value < 0.34f)
        {
            RecordAttackChoice("P3_Smoke");
            PerformPhase3SmokeBarrage();
            return true;
        }
        if (Time.time >= phase3LungeCooldownEndTime && !WasRecentlyUsed("P3_Lunge") && UnityEngine.Random.value < 0.44f)
        {
            RecordAttackChoice("P3_Lunge");
            PerformPhase3VineLunge();
            return true;
        }
        if (Time.time >= phase3RootsCooldownEndTime && !WasRecentlyUsed("P3_Roots") && UnityEngine.Random.value < 0.42f)
        {
            RecordAttackChoice("P3_Roots");
            PerformPhase3ToxicRoots();
            return true;
        }
        if (acidSpitTimer <= 0f)
        {
            RecordAttackChoice("P3_Acid");
            if (nextAcidSpitIsBurst) PerformPhase3AcidBurst();
            else PerformAcidSpit();
            nextAcidSpitIsBurst = !nextAcidSpitIsBurst;
            return true;
        }

        meleeTimer = 0.55f;
        return false;
    }

    /// <summary>
    /// Passo suave à frente durante golpes melee (compensa braço curto sem patinar e respeita NavMesh!).
    /// </summary>
    private IEnumerator SmoothMeleeLunge(float distance, float duration)
    {
        if (distance <= 0.05f || duration <= 0.02f) yield break;
        Vector3 start = transform.position;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 target = start + fwd * distance;
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            target = hit.position;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (IsDead || IsStunned) yield break;
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = 1f - Mathf.Pow(1f - t, 2f);
            Vector3 next = Vector3.Lerp(start, target, ease);
            if (agent != null && agent.enabled && agent.isOnNavMesh)
                agent.Warp(next);
            else
                transform.position = next;
            yield return null;
        }
    }

    /// <summary>
    /// Fase 2 — Punch Pesado -> Follow-up SEMPRE no Giro 360° (organizado com Trail, Braço Elástico e VFX de impacto)!
    /// </summary>
    private IEnumerator Phase2ComboRoutine(bool forceFollowUpSpin = false)
    {
        if (!CanInitiateAction) yield break;

        isAttacking = true;
        isExecutingCombo = true;
        isSprinting = false;
        bool chainIntoSpin360 = false;

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = 1.0f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
        }

        int baseDmg = phaseConfig != null ? phaseConfig.baseMeleeDamage : 28;
        BossArmStretch armStretch = GetComponent<BossArmStretch>();
        if (armStretch == null) armStretch = GetComponentInChildren<BossArmStretch>();

        try
        {
            BeginDebugAttackTracking("Punch (Combo)");
            // === HIT 1: SOCO PESADO (Usa 100% dos parâmetros manuais do Inspector!) ===
            if (animator != null)
            {
                animator.ResetTrigger("bossSwipe");
                animator.ResetTrigger("bossStomp");
                animator.ResetTrigger("bossJumpAttack");
                animator.ResetTrigger("bossPunch");
                animator.SetTrigger("bossPunch");
                animator.Play("BossPunch", 0, 0f);
                animator.speed = Mathf.Max(0.2f, punchAnimSpeedWindup);
            }
            if (armStretch != null)
            {
                armStretch.TriggerCustomStretch(
                    stretchRight: false,
                    stretchLeft: true,
                    multiplier: punchArmStretchMultiplier,
                    duration: punchArmStretchDuration,
                    delay: punchArmStretchDelay);
            }
            if (bossAudio != null) bossAudio.PlayAttackSwing("bossPunch");

            float windupPunch = Mathf.Max(0.08f, punchVfxAndHitboxDelay);
            float autoPunchTrail = Mathf.Max(0f, punchArmStretchDelay - 0.06f);
            float e1 = 0f;
            bool trailLit = false;
            float maxTrackPunch = Mathf.Min(0.40f, windupPunch * 0.45f);
            while (e1 < windupPunch)
            {
                if (IsDead || IsStunned) yield break;
                e1 += Time.deltaTime;
                if (e1 <= maxTrackPunch) HandleRotationSmooth(turnSmoothSpeed * 1.4f);
                if (!trailLit && e1 >= autoPunchTrail)
                {
                    trailLit = true;
                    if (leftHandHitbox != null) leftHandHitbox.OnAnimationEvent_EnableTrailOnly();
                }
                yield return null;
            }

            if (animator != null) animator.speed = Mathf.Max(0.2f, punchAnimSpeedImpact);
            Vector3 impactVfxPos = transform.position + transform.forward * 2.8f + Vector3.up * 1.35f;
            VFXManager.Play(VFXType.BossPunchImpact, impactVfxPos, Quaternion.LookRotation(transform.forward, Vector3.up));
            SpawnBossMeleeArcVFX(punchHitRange, punchHitHalfAngle * 2f, new Color(0.28f, 0.92f, 1f, 0.96f));
            if (leftHandHitbox != null) leftHandHitbox.EnableHitbox(punchHitboxDuration, baseDmg + 8, 17f, punchHitRange, punchHitHalfAngle, punchHitboxShape, punchRectWidth);
            ShowDebugHitboxWindow(ResolveGroundPosition(transform.position, transform.position.y), transform.forward, punchHitRange, punchHitHalfAngle * 2f, punchHitboxDuration, punchHitboxShape, punchRectWidth);
            TriggerCameraShake(0.26f, 0.16f);

            // Breve pausa rítmica após o Punch (0.45s)
            float beatElapsed = 0f;
            while (beatElapsed < 0.45f)
            {
                if (IsDead || IsStunned) yield break;
                beatElapsed += Time.deltaTime;
                if (beatElapsed > 0.18f) HandleRotationSmooth(turnSmoothSpeed * 1.3f);
                yield return null;
            }

            bool inSpinRange = playerTransform != null &&
                Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up).magnitude
                    <= Mathf.Clamp(spin360HitRadius, 3f, 12f);
            if ((forceFollowUpSpin || (inSpinRange && !recentAttackHistory.Contains("P2_Spin360"))) && !IsDead && !IsStunned)
            {
                chainIntoSpin360 = true;
            }
            else
            {
                isRecovering = true;
                yield return StartCoroutine(WaitForAnimatorStateToFinish("BossPunch", 1.8f));
            }
        }
        finally
        {
            if (animator != null) animator.speed = 1.0f;
            DesativarTodosOsTrails();
            isRecovering = false;
            isAttacking = false;
            isExecutingCombo = false;
            activeActionCoroutine = null;

            if (!chainIntoSpin360)
            {
                meleeTimer = 1.25f;
                globalActionCooldownEndTime = Time.time + 1.20f;
                if (agent != null && agent.enabled)
                {
                    agent.updateRotation = true;
                    if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                        agent.isStopped = false;
                }
            }
        }

        if (chainIntoSpin360 && !IsDead && !IsStunned)
        {
            RecordAttackChoice("P2_Spin360");
            activeActionCoroutine = StartCoroutine(BossSpin360Routine());
        }
    }

    /// <summary>
    /// Giro Cristalino 360° (usa 360 standing.anim no estado BossSpin360):
    /// 100% calibrável no Inspector (Trail, Braço Elástico, VFX e Hitbox Contínua) e compatível com continuação da Caçada de Espelhos!
    /// </summary>
    private IEnumerator BossSpin360Routine(bool ignoreRefractionLock = false, float startNormalizedTime = 0f)
    {
        if (!ignoreRefractionLock && !CanInitiateAction) yield break;

        isAttacking = true;
        isSprinting = false;

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = Mathf.Max(0.3f, spin360AnimSpeed);
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
        }

        try
        {
            BeginDebugAttackTracking("Giro 360°");
            Vector3 groundCenter = ResolveGroundPosition(transform.position, transform.position.y);
            float spinRadius = Mathf.Clamp(spin360HitRadius, 3.0f, 12.0f);
            GameObject ring = CreateGroundCircleTelegraph(groundCenter, spinRadius, new Color(0.95f, 0.25f, 0.85f, 0.90f));
            LineRenderer ringLr = ring != null ? ring.GetComponent<LineRenderer>() : null;

            float clampedStartNorm = Mathf.Clamp(startNormalizedTime, 0f, 0.65f);
            if (animator != null && animator.HasState(0, Animator.StringToHash("BossSpin360")))
            {
                animator.Play("BossSpin360", 0, clampedStartNorm);
            }
            else if (animator != null)
            {
                animator.Play("BossSwipe", 0, clampedStartNorm);
            }

            // Se começou da pose congelada da Caçada de Espelhos (~25-30%), encurta o windup proporcionalmente!
            float skippedSeconds = clampedStartNorm * (1.20f / Mathf.Max(0.3f, spin360AnimSpeed));
            float windup = clampedStartNorm > 0.01f
                ? Mathf.Max(0.20f, spin360VfxAndHitboxDelay - skippedSeconds)
                : Mathf.Max(0.08f, spin360VfxAndHitboxDelay);
            float effStretchDelay = Mathf.Max(0f, spin360ArmStretchDelay - skippedSeconds);
            float effTrailDelay = Mathf.Max(0f, effStretchDelay - 0.06f);

            BossArmStretch armStretch = GetComponent<BossArmStretch>();
            if (armStretch == null) armStretch = GetComponentInChildren<BossArmStretch>();
            if (armStretch != null)
            {
                armStretch.TriggerCustomStretch(
                    stretchRight: true,
                    stretchLeft: true,
                    multiplier: spin360ArmStretchMultiplier,
                    duration: spin360ArmStretchDuration,
                    delay: effStretchDelay);
            }
            if (bossAudio != null) bossAudio.PlayAttackSwing("bossSwipe");

            float elapsed = 0f;
            bool trailsLit = false;
            while (elapsed < windup)
            {
                if (IsDead || IsStunned) yield break;
                elapsed += Time.deltaTime;
                if (!trailsLit && elapsed >= effTrailDelay)
                {
                    trailsLit = true;
                    if (rightHandHitbox != null) rightHandHitbox.OnAnimationEvent_EnableTrailOnly();
                    if (leftHandHitbox != null) leftHandHitbox.OnAnimationEvent_EnableTrailOnly();
                }
                if (ringLr != null && elapsed > windup * 0.55f)
                {
                    float pulse = (Mathf.Sin(elapsed * 34f) + 1f) * 0.5f;
                    Color c = Color.Lerp(new Color(0.95f, 0.25f, 0.85f, 0.95f), Color.white, pulse * 0.65f);
                    ringLr.startColor = c;
                    ringLr.endColor = c;
                }
                yield return null;
            }

            ClearActiveMeleeTelegraph();
            int dmg = phaseConfig != null ? phaseConfig.baseMeleeDamage + 5 : 33;

            // VFX de Slash + Anel Duplo 360° sincronizado com o giro dos braços esticados!
            VFXManager.Play(VFXType.BossSwipeImpact, transform.position + Vector3.up * 1.35f, Quaternion.LookRotation(transform.forward, Vector3.up));
            SpawnBossMeleeArcVFX(spinRadius, 355f, new Color(0.95f, 0.25f, 0.90f, 0.96f));
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(groundCenter + Vector3.up * 0.14f, spinRadius, new Color(0.95f, 0.25f, 0.90f, 0.95f), new Color(0.25f, 0.90f, 1f, 0f), 0.34f, 0.75f);
            TriggerCameraShake(0.30f, 0.18f);

            // Hitbox CONTÍNUA durante spin360HitboxDuration respeitando formato (Circle / ConeArc / Rectangle), raio e largura!
            bool hitPlayerThisSpin = false;
            float activeSpinElapsed = 0f;
            float activeSpinWindow = Mathf.Clamp(spin360HitboxDuration, 0.10f, 1.5f);
            Vector3 spinFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (spinFwd.sqrMagnitude < 0.001f) spinFwd = Vector3.forward;
            spinFwd.Normalize();
            Vector3 spinRight = Vector3.Cross(Vector3.up, spinFwd).normalized;
            ShowDebugHitboxWindow(groundCenter, spinFwd, spinRadius, spin360HitHalfAngle * 2f, activeSpinWindow, spin360HitboxShape, spin360RectWidth);
            while (activeSpinElapsed < activeSpinWindow)
            {
                if (IsDead || IsStunned) yield break;
                activeSpinElapsed += Time.deltaTime;

                if (!hitPlayerThisSpin)
                {
                    if (playerTransform == null) playerTransform = FindPlayerTransform();
                    if (playerTransform != null)
                    {
                        Vector3 flatToP = Vector3.ProjectOnPlane(playerTransform.position - groundCenter, Vector3.up);
                        float planarDist = flatToP.magnitude;
                        float heightDiff = Mathf.Abs(playerTransform.position.y - groundCenter.y);

                        bool hitInsideShape = false;
                        if (heightDiff <= 2.9f)
                        {
                            if (spin360HitboxShape == BossMeleeHitboxShape.Circle)
                            {
                                hitInsideShape = planarDist <= spinRadius + 0.18f;
                            }
                            else if (spin360HitboxShape == BossMeleeHitboxShape.Rectangle)
                            {
                                float fwdD = Vector3.Dot(flatToP, spinFwd);
                                float sideD = Mathf.Abs(Vector3.Dot(flatToP, spinRight));
                                hitInsideShape = fwdD >= -0.20f && fwdD <= (spinRadius + 0.18f) && sideD <= (spin360RectWidth * 0.5f + 0.18f);
                            }
                            else // ConeArc
                            {
                                Vector3 dirP = planarDist > 0.01f ? (flatToP / planarDist) : spinFwd;
                                hitInsideShape = planarDist <= (spinRadius + 0.15f) && Vector3.Angle(spinFwd, dirP) <= spin360HitHalfAngle;
                            }
                        }

                        if (hitInsideShape)
                        {
                            PlayerHealth ph = playerTransform.GetComponent<PlayerHealth>();
                            if (ph == null) ph = playerTransform.GetComponentInParent<PlayerHealth>();
                            if (ph != null)
                            {
                                hitPlayerThisSpin = true;
                                bool wasInvuln = ph.isInvulnerable;
                                ph.TakeDamage(dmg, gameObject);
                                if (!wasInvuln)
                                {
                                    VFXManager.Play(VFXType.BossSwipeImpact, playerTransform.position + Vector3.up * 1.1f, Quaternion.identity);

                                    Vector3 pushDir = Vector3.ProjectOnPlane(playerTransform.position - groundCenter, Vector3.up);
                                    if (pushDir.sqrMagnitude < 0.001f) pushDir = transform.forward;
                                    pushDir.Normalize();
                                    PlayerM pm = ph.GetComponent<PlayerM>();
                                    if (pm == null) pm = ph.GetComponentInParent<PlayerM>();
                                    if (pm != null) pm.ApplyExternalKnockback(pushDir * 16.5f, 0.24f);
                                    TriggerHeavyPlayerHitFeedback(0.34f, 0.26f, 0.045f);
                                }
                            }
                        }
                    }
                }
                yield return null;
            }

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("BossSpin360", 1.8f));
        }
        finally
        {
            EndDebugAttackTracking();
            ClearActiveMeleeTelegraph();
            DesativarTodosOsTrails();
            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isAttacking = false;
            activeActionCoroutine = null;

            if (!ignoreRefractionLock)
            {
                meleeTimer = 1.35f;
                globalActionCooldownEndTime = Time.time + 1.30f;
                if (agent != null && agent.enabled)
                {
                    agent.updateRotation = true;
                    if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                        agent.isStopped = false;
                }
            }
        }
    }

    /// <summary>
    /// Pré-seleciona o ataque da Caçada dos Espelhos (Stomp, Swipe, Punch ou Giro 360°)
    /// ANTES de gerar os 3 hologramas, para que todos os 3 já fiquem congelados em ~30% da pose desse ataque!
    /// </summary>
    public string SelectMirrorAmbushAttackByDistance(float distToPlayer)
    {
        if (distToPlayer <= 6.4f)
        {
            float r = UnityEngine.Random.value;
            if (r < 0.30f) return "bossStomp";
            if (r < 0.60f) return "bossSpin360";
            if (r < 0.82f) return "bossPunch";
            return "bossSwipe";
        }
        float rFar = UnityEngine.Random.value;
        if (rFar < 0.40f) return "bossStomp";
        if (rFar < 0.75f) return "bossPunch";
        return "bossSpin360";
    }

    /// <summary>
    /// Coloca o esqueleto do Boss exatamente na pose de preview (~30%) do ataque sorteado
    /// para que os 3 hologramas espelhados assem-se com essa pose (ex: pé erguido no Stomp!) e pausa o Animator.
    /// </summary>
    public void PrepareMirrorPreviewPose(string attackKey, float normalizedTime)
    {
        if (animator == null) return;

        string stateName = "STOMP";
        if (attackKey == "bossSwipe") stateName = "BossSwipe";
        else if (attackKey == "bossPunch") stateName = "BossPunch";
        else if (attackKey == "bossStomp") stateName = "STOMP";
        else if (attackKey == "bossSpin360")
        {
            stateName = animator.HasState(0, Animator.StringToHash("BossSpin360")) ? "BossSpin360" : "BossSwipe";
        }

        float clampedNorm = Mathf.Clamp(normalizedTime, 0.05f, 0.60f);
        animator.speed = 1f;
        animator.SetBool("IsWalking", false);
        animator.SetBool("isSprinting", false);
        animator.SetFloat("Speed", 0f);
        animator.Play(stateName, 0, clampedNorm);
        animator.Update(0f); // Avalia imediatamente todos os ossos para o BakeMesh dos 3 hologramas!
        animator.speed = 0f; // Mantém a pose congelada até a revelação!
    }

    public void RestoreAnimatorSpeedAfterMirrorPreview()
    {
        if (animator != null && animator.speed < 0.01f)
        {
            animator.speed = 1f;
        }
    }

    /// <summary>
    /// Executa o ataque previamente telegrafado na pose congelada (~30%) dos 3 hologramas,
    /// continuando a animação exatamente de onde estava (ataque mais rápido e legível!).
    /// </summary>
    public IEnumerator ExecutePreselectedMirrorAmbushAttack(string attackKey, float startNormalizedTime)
    {
        if (IsDead || IsStunned)
        {
            RestoreAnimatorSpeedAfterMirrorPreview();
            yield break;
        }

        RestoreAnimatorSpeedAfterMirrorPreview();

        // Encara o jogador instantaneamente na revelação e faz um passo-sombra ultrarrápido (0.13s)
        // caso o jogador esteja fora do alcance efetivo do golpe escolhido — ficar parado é SEMPRE punido!
        if (playerTransform == null) playerTransform = FindPlayerTransform();
        if (playerTransform != null)
        {
            Vector3 toP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
            float dist = toP.magnitude;
            if (dist > 0.05f)
            {
                transform.rotation = Quaternion.LookRotation(toP / dist, Vector3.up);
            }

            float guaranteedReach = 5.0f;
            if (attackKey == "bossSpin360") guaranteedReach = Mathf.Max(5.8f, spin360HitRadius - 0.6f);
            else if (attackKey == "bossPunch") guaranteedReach = Mathf.Max(7.8f, punchHitRange - 1.2f);
            else if (attackKey == "bossStomp") guaranteedReach = 9.8f;
            else if (attackKey == "bossSwipe") guaranteedReach = Mathf.Max(4.8f, swipeHitRange - 0.4f);

            if (dist > guaranteedReach && dist > 2.2f)
            {
                float stepDist = Mathf.Min(5.8f, dist - Mathf.Min(3.2f, guaranteedReach * 0.65f));
                Vector3 dest = transform.position + (toP / dist) * stepDist;
                if (NavMesh.SamplePosition(dest, out NavMeshHit hit, 4.5f, NavMesh.AllAreas))
                    dest = hit.position;
                float dElapsed = 0f;
                Vector3 dStart = transform.position;
                while (dElapsed < 0.13f && !IsDead && !IsStunned)
                {
                    dElapsed += Time.deltaTime;
                    Vector3 next = Vector3.Lerp(dStart, dest, Mathf.Clamp01(dElapsed / 0.13f));
                    if (agent != null && agent.enabled) agent.Warp(next);
                    else transform.position = next;
                    yield return null;
                }
            }
        }

        if (attackKey == "bossSpin360")
        {
            yield return StartCoroutine(BossSpin360Routine(ignoreRefractionLock: true, startNormalizedTime: startNormalizedTime));
        }
        else if (attackKey == "bossSwipe" || attackKey == "bossPunch" || attackKey == "bossStomp")
        {
            yield return StartCoroutine(PerformMeleeAttack(attackKey, ignoreRefractionLock: true, startNormalizedTime: startNormalizedTime));
        }
        else
        {
            yield return StartCoroutine(PerformMeleeAttack("bossStomp", ignoreRefractionLock: true, startNormalizedTime: startNormalizedTime));
        }
    }

    /// <summary>
    /// Chamado pela Caçada dos Espelhos (BossPhase2_Refraction) ao se materializar:
    /// avalia a distância real do player e executa Giro 360°, Swipe, Punch ou Stomp!
    /// </summary>
    public IEnumerator ExecuteMirrorAmbushAttackByDistance(float distToPlayer)
    {
        string selected = SelectMirrorAmbushAttackByDistance(distToPlayer);
        yield return StartCoroutine(ExecutePreselectedMirrorAmbushAttack(selected, 0f));
    }

    /// <summary>
    /// RAJADA STAR REFORMULADA (FASE 2):
    /// 1. Toca PowerUp e invoca 5 cristais da Estrela saindo de dentro do Boss para orbitar ao redor dele como aura de poder!
    /// 2. Aponta para frente (SpellStunSimple) e dispara os 5 cristais em sequência com trajetórias curvas, vivas e levemente aleatórias!
    /// </summary>
    private IEnumerator BossCrystalBarrageRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        isSprinting = false;
        List<GameObject> orbitingCrystals = new List<GameObject>();

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = 1.15f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            animator.ResetTrigger("PowerUp");
            animator.SetTrigger("PowerUp");
            animator.Play("PowerUp", 0, 0f);
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            EnsureStarSpikeVisualCache();
            PlayPowerUpSound();
            TriggerCameraShake(0.24f, 0.14f);

            // === FASE 1: INVOCAÇÃO DOS 5 CRISTAIS SAINDO DE DENTRO DO BOSS E ORBITANDO AO REDOR DELE ===
            const int crystalCount = 5;
            Vector3 chestCenter = transform.position + Vector3.up * 2.0f;

            for (int i = 0; i < crystalCount; i++)
            {
                GameObject cObj = CreateNormalizedStarCrystalObject(chestCenter, transform.forward);
                orbitingCrystals.Add(cObj);
            }

            float summonDur = 1.15f;
            float elapsed = 0f;
            while (elapsed < summonDur)
            {
                if (IsDead || IsStunned) yield break;
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / summonDur);
                float easeOut = 1f - Mathf.Pow(1f - t, 3f);

                HandleRotationSmooth(turnSmoothSpeed * 1.1f);
                chestCenter = transform.position + Vector3.up * 2.0f;

                for (int i = 0; i < orbitingCrystals.Count; i++)
                {
                    if (orbitingCrystals[i] == null) continue;
                    float baseAng = (i * (360f / crystalCount)) + elapsed * 135f;
                    float rad = baseAng * Mathf.Deg2Rad;
                    float r = Mathf.Lerp(0.35f, 2.75f, easeOut);
                    float yWave = Mathf.Sin(elapsed * 5.0f + i * 1.3f) * 0.28f;
                    Vector3 pos = chestCenter + new Vector3(Mathf.Cos(rad) * r, yWave + 0.25f, Mathf.Sin(rad) * r);
                    orbitingCrystals[i].transform.position = pos;

                    Vector3 lookDir = playerTransform != null
                        ? (playerTransform.position + Vector3.up * 1.1f - pos)
                        : transform.forward;
                    if (lookDir.sqrMagnitude > 0.01f)
                        orbitingCrystals[i].transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                }
                yield return null;
            }

            if (IsDead || IsStunned) yield break;

            // === FASE 2: APONTA PARA FRENTE (SpellStunSimple) E DISPARA OS 5 CRISTAIS COM CURVA VIVA! ===
            if (animator != null)
            {
                animator.speed = 1.25f;
                animator.ResetTrigger("SimpleCast");
                animator.SetTrigger("SimpleCast");
                animator.Play("SpellStunSimple", 0, 0f);
            }

            // Breve pausa de mira (0.28s) mantendo os 5 cristais vibrando ao redor antes de começar a disparar
            float aimPause = 0.28f;
            float aimElapsed = 0f;
            while (aimElapsed < aimPause)
            {
                if (IsDead || IsStunned) yield break;
                aimElapsed += Time.deltaTime;
                HandleRotationSmooth(turnSmoothSpeed * 1.6f);
                yield return null;
            }

            // Lança cada cristal em sequência rápida (0.14s) com arco inicial aleatório + curva suave em direção ao player!
            for (int i = 0; i < orbitingCrystals.Count; i++)
            {
                if (IsDead || IsStunned) yield break;
                GameObject cObj = orbitingCrystals[i];
                orbitingCrystals[i] = null; // transfere posse para o projétil em voo

                if (cObj != null)
                {
                    PlayPillarSummonSound();
                    Vector3 toPlayer = playerTransform != null
                        ? (playerTransform.position + Vector3.up * 1.15f - cObj.transform.position)
                        : transform.forward;
                    if (toPlayer.sqrMagnitude < 0.01f) toPlayer = transform.forward;
                    toPlayer.Normalize();

                    // Flare inicial orgânico diferente em cada disparo (nunca linha reta robótica!)
                    float yawFlare = UnityEngine.Random.Range(-28f, 28f);
                    float pitchFlare = UnityEngine.Random.Range(-5f, 9f);
                    Vector3 initialDir = (Quaternion.Euler(pitchFlare, yawFlare, 0f) * toPlayer).normalized;

                    // Offset leve aleatório na curva para manter esquiva divertida e viva
                    Vector3 randOffset = new Vector3(UnityEngine.Random.Range(-1.15f, 1.15f), 0f, UnityEngine.Random.Range(-1.15f, 1.15f));

                    ActivateStarCrystalProjectile(cObj, initialDir, playerTransform, randOffset);
                }

                // Os cristais restantes continuam orbitando suavemente enquanto esperam sua vez!
                float waitStep = 0.14f;
                float stepE = 0f;
                while (stepE < waitStep)
                {
                    if (IsDead || IsStunned) yield break;
                    stepE += Time.deltaTime;
                    HandleRotationSmooth(turnSmoothSpeed * 1.2f);
                    for (int j = i + 1; j < orbitingCrystals.Count; j++)
                    {
                        if (orbitingCrystals[j] == null) continue;
                        orbitingCrystals[j].transform.RotateAround(transform.position + Vector3.up * 2.0f, Vector3.up, 120f * Time.deltaTime);
                    }
                    yield return null;
                }
            }

            TriggerCameraShake(0.22f, 0.14f);
            if (showDebugLog) Debug.Log("[BossController] ⭐ Fase 2 — Rajada Star (PowerUp + 5 Cristais Curvos Vivos) lançada!");

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("SpellStunSimple", 1.6f));
        }
        finally
        {
            for (int i = 0; i < orbitingCrystals.Count; i++)
            {
                if (orbitingCrystals[i] != null) Destroy(orbitingCrystals[i]);
            }
            orbitingCrystals.Clear();

            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;

            SetAttackRecovery(1.30f, canChain: true);

            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    /// <summary>
    /// ATAQUE RARO ANTI-KITING (FASE 2 — LONGA DISTÂNCIA): Linha de Espinhos Ultrarrápida, 3x mais longa (~45m),
    /// espinhos menores, inclinados para frente e bem desordenados/selvagens (dano só na erupção + obstáculos sólidos!).
    /// </summary>
    public void PerformBossSpikeLine()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(BossSpikeLineRoutine());
    }

    private IEnumerator BossSpikeLineRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        isSprinting = false;
        GameObject lineTelegraph = null;
        List<Transform> lineSpikes = new List<Transform>();

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.speed = 1.45f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            animator.ResetTrigger("bossSwipe");
            animator.ResetTrigger("bossPunch");
            animator.ResetTrigger("bossStomp");
            animator.ResetTrigger("bossJumpAttack");
            animator.ResetTrigger("BossSpellWide");
            animator.ResetTrigger("SimpleCast");
            animator.SetTrigger("SimpleCast");
            animator.Play("SpellStunSimple", 0, 0f);
        }

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            if (playerTransform != null)
            {
                Vector3 toP = Vector3.ProjectOnPlane(PredictGroundTarget(0.38f, 3f) - transform.position, Vector3.up);
                if (toP.sqrMagnitude > 0.001f)
                    transform.rotation = Quaternion.LookRotation(toP.normalized, Vector3.up);
            }

            Vector3 originGround = ResolveGroundPosition(transform.position, transform.position.y);
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            const float totalLength = 46.0f;
            // A faixa cobre o raio dos espinhos e o desvio lateral, inclusive nas extremidades.
            lineTelegraph = new GameObject("VFX_FastSpikeLineTelegraph");
            lineTelegraph.transform.position = originGround + Vector3.up * 0.10f;
            LineRenderer lr = lineTelegraph.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            const float firstSpike = 2.2f;
            const float hitRadius = 2.05f;
            const float lateralJitter = 0.25f;
            lr.alignment = LineAlignment.TransformZ;
            lineTelegraph.transform.rotation = Quaternion.LookRotation(Vector3.up, fwd);
            lr.startWidth = lr.endWidth = 2f * (hitRadius + lateralJitter);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            Material sharedSpikeLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
            if (sharedSpikeLineMat != null) lr.sharedMaterial = sharedSpikeLineMat;
            lr.startColor = new Color(1f, 0.22f, 0.55f, 0.42f);
            lr.endColor = new Color(0.25f, 0.96f, 1f, 0.34f);
            lr.SetPosition(0, originGround + Vector3.up * 0.10f + fwd * (firstSpike - hitRadius));
            lr.SetPosition(1, originGround + Vector3.up * 0.10f + fwd * (totalLength + hitRadius));

            PlayPillarSummonSound();
            TriggerCameraShake(0.18f, 0.12f);

            yield return new WaitForSeconds(0.52f);
            if (IsDead || IsStunned) yield break;

            if (lineTelegraph != null) { Destroy(lineTelegraph); lineTelegraph = null; }

            GameObject prefabUse = wideSpinhoPrefab;
            if (prefabUse == null)
            {
                BossPhase1_MestreDoSolo mestre = GetComponent<BossPhase1_MestreDoSolo>();
                if (mestre != null && mestre.espinhoPrefab != null)
                    prefabUse = mestre.espinhoPrefab;
            }

            // 2. Erupção CAÓTICA/BAGUNÇADA em cascata ultrarrápida (até ~46m!), espinhos menores e inclinados para frente tentando furar!
            PlaySuperAttack360Sound();
            float cursorDist = firstSpike;
            int spawnedIdx = 0;

            while (cursorDist <= totalLength && spawnedIdx < 32)
            {
                if (IsDead || IsStunned) yield break;

                float latOffset = UnityEngine.Random.Range(-lateralJitter, lateralJitter);
                Vector3 rawPos = originGround + fwd * cursorDist + right * latOffset;
                Vector3 targetGround = ResolveGroundPosition(rawPos, originGround.y);
                Vector3 startUnder = targetGround + Vector3.down * 3.0f;

                if (prefabUse != null)
                {
                    // Inclina 24° a 38° PARA FRENTE (na direção do player!) + leve torção orgânica lateral!
                    float forwardTilt = UnityEngine.Random.Range(24f, 38f);
                    float yawJitter = UnityEngine.Random.Range(-22f, 22f);
                    float rollJitter = UnityEngine.Random.Range(-16f, 16f);
                    Quaternion spikeRot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(forwardTilt, yawJitter, rollJitter);

                    GameObject spikeObj = Instantiate(prefabUse, startUnder, spikeRot);
                    Vector3 sc = spikeObj.transform.localScale;
                    // Bem mais grossos e imponentes (área real difícil de ignorar!)
                    float sizeRand = UnityEngine.Random.Range(1.15f, 1.55f);
                    float heightRand = UnityEngine.Random.Range(1.15f, 1.55f);
                    spikeObj.transform.localScale = new Vector3(sc.x * sizeRand, sc.y * heightRand, sc.z * sizeRand);

                    SpikeDamageDealer dealer = spikeObj.GetComponent<SpikeDamageDealer>();
                    if (dealer == null) dealer = spikeObj.AddComponent<SpikeDamageDealer>();
                    dealer.damage = Mathf.Min(wideSpikeDamage, 32);
                    dealer.eruptionHitRadius = hitRadius;
                    dealer.minSolidRadius = 0.95f;
                    dealer.maxSolidRadius = 1.55f;

                    lineSpikes.Add(spikeObj.transform);
                    StartCoroutine(EmergeSingleFastSpikeRoutine(spikeObj.transform, startUnder, targetGround, 0.07f));
                }

                if (spawnedIdx % 5 == 0) TriggerCameraShake(0.10f, 0.09f);
                spawnedIdx++;
                cursorDist += UnityEngine.Random.Range(1.15f, 2.05f);
                yield return new WaitForSeconds(0.022f);
            }

            if (showDebugLog) Debug.Log($"[BossController] ⚡ Fase 2 — Linha Caótica de {spawnedIdx} Espinhos Inclinados (até 46m) disparada!");

            // Mantém a barreira sólida no solo por 0.85s (0 dano ao encostar!) e explode em cascata cosmética!
            yield return new WaitForSeconds(0.85f);

            for (int i = 0; i < lineSpikes.Count; i++)
            {
                if (lineSpikes[i] != null)
                {
                    StartCoroutine(ShatterSpikeCosmeticallyRoutine(lineSpikes[i].gameObject));
                    if (i % 2 == 0) yield return new WaitForSeconds(0.018f);
                }
            }
            lineSpikes.Clear();

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("SpellStunSimple", 1.3f));
        }
        finally
        {
            if (lineTelegraph != null) Destroy(lineTelegraph);
            for (int i = 0; i < lineSpikes.Count; i++)
            {
                if (lineSpikes[i] != null) Destroy(lineSpikes[i].gameObject);
            }
            lineSpikes.Clear();

            if (animator != null) animator.speed = 1.0f;
            isRecovering = false;
            isCastingSpell = false;
            activeActionCoroutine = null;

            SetAttackRecovery(1.30f, canChain: true);

            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    private IEnumerator EmergeSingleFastSpikeRoutine(Transform spike, Vector3 fromPos, Vector3 toPos, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration && spike != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
            spike.position = Vector3.Lerp(fromPos, toPos, t);
            yield return null;
        }
        if (spike != null) spike.position = toPos;
    }

    /// <summary>
    /// ATAQUE ASSINATURA (FASE 2): PUXÃO ELÁSTICO (Elastic Arm Grab / Pull)!
    /// O Boss aponta o braço para o jogador (SpellStunSimple), estica o braço elástico com um chicote de energia
    /// prismática (16.5m) e, se acertar, ARRASTA o jogador pela arena direto para a frente dele,
    /// emendando imediatamente num Swipe ou Giro 360°!
    /// </summary>
    public void PerformBossElasticPull()
    {
        if (!CanInitiateAction) return;
        activeActionCoroutine = StartCoroutine(BossElasticPullRoutine());
    }

    private IEnumerator BossElasticPullRoutine()
    {
        if (!CanInitiateAction) yield break;

        isCastingSpell = true;
        isSprinting = false;
        bool chainedFollowUp = false;
        GameObject sightLine = null;
        GameObject tetherObj = null;
        GameObject tipOrb = null;

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }

        if (animator != null)
        {
            // Usa SpellStunSimple (mesma animação do Stun do Céu!) com velocidade calibrável no Inspector/F8!
            animator.speed = Mathf.Clamp(grabAnimSpeed, 0.5f, 2.0f);
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            animator.ResetTrigger("bossSwipe");
            animator.ResetTrigger("bossPunch");
            animator.ResetTrigger("bossStomp");
            animator.ResetTrigger("bossJumpAttack");
            animator.ResetTrigger("BossSpellWide");
            animator.ResetTrigger("SimpleCast");
            animator.SetTrigger("SimpleCast");
            animator.Play("SpellStunSimple", 0, 0f);
        }

        BeginDebugAttackTracking("GRAB");

        try
        {
            if (playerTransform == null) playerTransform = FindPlayerTransform();
            PlayPillarSummonSound();

            // 1. MIRA & INDICADOR RETANGULAR NO CHÃO (100% sincronizado: braço + chicote + hitbox saem JUNTOS em grabArmStretchDelay!)
            float pullRange = Mathf.Clamp(grabRange, 3.0f, 24.0f);
            float pullWidth = Mathf.Clamp(grabWidth, 0.8f, 6.0f);
            float pullHalfWidth = pullWidth * 0.5f;
            float launchDelay = Mathf.Max(0.12f, grabArmStretchDelay);
            grabHitboxDelay = launchDelay;
            float stretchMult = Mathf.Clamp(grabArmStretchMultiplier, 1.0f, 8.0f);
            float trackCutoff = launchDelay * 0.65f;

            bool handFlashDone = false;
            float currentAppliedStretch = 1.0f;
            const float synchronizedLaunchDur = 0.22f; // Braço e chicote estendem JUNTOS nessa mesma curva!

            BossArmStretch armStretch = GetComponent<BossArmStretch>();
            if (armStretch == null) armStretch = GetComponentInChildren<BossArmStretch>(true);
            if (armStretch != null)
            {
                armStretch.FindBones();
                armStretch.ClearManualStretch(grabUseRightArm);
            }

            // Estado ao vivo do chicote atualizado SEMPRE em OnPostStretchLateUpdate (DEPOIS do esticamento dos ossos!)
            // garantindo que o chicote e o orbe saiam EXATAMENTE da palma da mão esticada com 0 atraso de frame!
            LineRenderer activeTetherLr = null;
            Transform activeTipOrbTf = null;
            bool isOrbChargingInHand = true;
            Vector3 liveTetherEndPoint = transform.position + Vector3.up * 1.25f + transform.forward * 2f;
            float liveTetherWavePhase = 0f;
            float prevTimeScaleBeforePullSlowMo = 1.0f;
            bool pullSlowMoActive = false;

            System.Action syncGrabVisualsPostStretch = () =>
            {
                Vector3 exactPalmPos = armStretch != null
                    ? armStretch.GetStretchedHandWorldPosition(grabUseRightArm)
                    : (transform.position + Vector3.up * 1.75f + transform.forward * 1.0f);

                if (isOrbChargingInHand)
                {
                    if (activeTipOrbTf != null) activeTipOrbTf.position = exactPalmPos;
                }
                else if (activeTetherLr != null)
                {
                    UpdateElasticTetherVisual(activeTetherLr, activeTipOrbTf, exactPalmPos, liveTetherEndPoint, liveTetherWavePhase);
                }
            };

            if (armStretch != null) armStretch.OnPostStretchLateUpdate += syncGrabVisualsPostStretch;

            try
            {
                // Marcação no chão com contorno retangular EXATO (grabRange x grabWidth) + feixe central!
                sightLine = new GameObject("VFX_ElasticPullSightline");
                Material sharedGrabLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();

                // Borda retangular exata no chão (sobe/desce 1:1 com grabRange e grabWidth!)
                LineRenderer borderLr = sightLine.AddComponent<LineRenderer>();
                borderLr.positionCount = 5;
                borderLr.loop = false;
                borderLr.useWorldSpace = true;
                borderLr.startWidth = 0.16f;
                borderLr.endWidth = 0.16f;
                borderLr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                borderLr.receiveShadows = false;
                if (sharedGrabLineMat != null) borderLr.sharedMaterial = sharedGrabLineMat;

                // Faixa central luminosa preenchendo o corredor
                GameObject fillBeamObj = new GameObject("GrabFillBeam");
                fillBeamObj.transform.SetParent(sightLine.transform, false);
                LineRenderer sLr = fillBeamObj.AddComponent<LineRenderer>();
                sLr.positionCount = 2;
                sLr.useWorldSpace = true;
                sLr.startWidth = pullWidth;
                sLr.endWidth = pullWidth;
                sLr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sLr.receiveShadows = false;
                if (sharedGrabLineMat != null) sLr.sharedMaterial = sharedGrabLineMat;

                // Orbe de energia brilhante carregando na palma da mão durante o preparo
                tipOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                tipOrb.name = "VFX_ElasticPullClawTip";
                Collider tipCol = tipOrb.GetComponent<Collider>();
                if (tipCol != null) Destroy(tipCol);
                Renderer tipRend = tipOrb.GetComponent<Renderer>();
                if (tipRend != null)
                {
                    Shader orbSh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                    Material orbMat = new Material(orbSh);
                    orbMat.color = new Color(0.20f, 0.98f, 1f, 1f);
                    tipRend.material = orbMat;
                }
                activeTipOrbTf = tipOrb.transform;

                // FASE 1: PREPARO (0.00s -> grabArmStretchDelay): braço 100% normal até o instante exato do disparo!
                float aimElapsed = 0f;
                while (aimElapsed < launchDelay)
                {
                    if (IsDead || IsStunned) yield break;
                    aimElapsed += Time.deltaTime;
                    launchDelay = Mathf.Max(0.12f, grabArmStretchDelay);
                    grabHitboxDelay = launchDelay;
                    trackCutoff = launchDelay * 0.65f;
                    float prog = Mathf.Clamp01(aimElapsed / launchDelay);

                    pullRange = Mathf.Clamp(grabRange, 3.0f, 24.0f);
                    pullWidth = Mathf.Clamp(grabWidth, 0.8f, 6.0f);
                    pullHalfWidth = pullWidth * 0.5f;
                    stretchMult = Mathf.Clamp(grabArmStretchMultiplier, 1.0f, 8.0f);

                    // Acompanha o player nos primeiros 65% do preparo e TRAVA nos últimos 35% para esquiva justa!
                    Vector3 aimFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    if (aimFwd.sqrMagnitude < 0.001f) aimFwd = Vector3.forward;
                    if (aimElapsed <= trackCutoff)
                    {
                        HandleRotationSmooth(turnSmoothSpeed * 2.4f);
                        aimFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                        if (aimFwd.sqrMagnitude < 0.001f) aimFwd = Vector3.forward;
                    }

                    // Mira procedural 3D do braço para BAIXO na altura do peito do player (compensa altura do Boss!)
                    if (armStretch != null)
                    {
                        Vector3 chestAimPoint;
                        if (playerTransform != null && aimElapsed <= trackCutoff)
                        {
                            chestAimPoint = playerTransform.position + Vector3.up * 1.10f;
                        }
                        else
                        {
                            float aimRefDist = playerTransform != null
                                ? Mathf.Clamp(Vector3.Distance(
                                    new Vector3(transform.position.x, 0f, transform.position.z),
                                    new Vector3(playerTransform.position.x, 0f, playerTransform.position.z)), 4.0f, pullRange)
                                : Mathf.Min(9.0f, pullRange);
                            float chestY = playerTransform != null ? (playerTransform.position.y + 1.10f) : (transform.position.y + 1.10f);
                            chestAimPoint = new Vector3(
                                transform.position.x + aimFwd.x * aimRefDist,
                                chestY,
                                transform.position.z + aimFwd.z * aimRefDist);
                        }
                        // Sobe suavemente o peso da mira nos últimos 55% do preparo (quando o Boss levanta o braço para apontar)
                        float aimW = Mathf.SmoothStep(0f, 1.0f, Mathf.Clamp01((prog - 0.35f) / 0.55f));
                        armStretch.SetArmAimTarget(grabUseRightArm, chestAimPoint, aimW);
                    }

                    Vector3 groundOrig = ResolveGroundPosition(transform.position, transform.position.y);
                    Vector3 aimRight = Vector3.Cross(Vector3.up, aimFwd).normalized;

                    float pulse = prog > 0.65f ? ((Mathf.Sin(aimElapsed * 42f) + 1f) * 0.5f) : 0f;
                    Vector3 pNear = groundOrig + Vector3.up * 0.09f + aimFwd * 0.6f;
                    Vector3 pFar = groundOrig + Vector3.up * 0.09f + aimFwd * pullRange;

                    if (borderLr != null)
                    {
                        Vector3 bl = pNear - aimRight * pullHalfWidth;
                        Vector3 br = pNear + aimRight * pullHalfWidth;
                        Vector3 tr = pFar + aimRight * pullHalfWidth;
                        Vector3 tl = pFar - aimRight * pullHalfWidth;
                        borderLr.SetPosition(0, bl);
                        borderLr.SetPosition(1, tl);
                        borderLr.SetPosition(2, tr);
                        borderLr.SetPosition(3, br);
                        borderLr.SetPosition(4, bl);
                        Color bCol = Color.Lerp(new Color(0.20f, 0.96f, 1f, Mathf.Lerp(0.55f, 0.98f, prog)), Color.white, pulse * 0.70f);
                        borderLr.startColor = bCol;
                        borderLr.endColor = bCol;
                    }

                    if (sLr != null)
                    {
                        sLr.startWidth = pullWidth;
                        sLr.endWidth = pullWidth;
                        sLr.SetPosition(0, pNear);
                        sLr.SetPosition(1, pFar);
                        Color baseA = new Color(0.15f, 0.95f, 1f, Mathf.Lerp(0.16f, 0.42f, prog));
                        Color baseB = new Color(1f, 0.22f, 0.85f, Mathf.Lerp(0.14f, 0.38f, prog));
                        sLr.startColor = Color.Lerp(baseA, Color.white, pulse * 0.45f);
                        sLr.endColor = Color.Lerp(baseB, Color.white, pulse * 0.45f);
                    }

                    if (tipOrb != null)
                    {
                        float orbSize = Mathf.Lerp(0.22f, 0.82f, prog);
                        tipOrb.transform.localScale = Vector3.one * orbSize;
                    }

                    if (!handFlashDone && aimElapsed >= trackCutoff)
                    {
                        handFlashDone = true;
                        Vector3 flashPos = armStretch != null
                            ? armStretch.GetStretchedHandWorldPosition(grabUseRightArm)
                            : (transform.position + Vector3.up * 1.75f + aimFwd * 0.8f);
                        VFXManager.Play(VFXType.ImpactFrame, flashPos, Quaternion.identity);
                    }
                    yield return null;
                }

                if (IsDead || IsStunned) yield break;
                if (sightLine != null) { Destroy(sightLine); sightLine = null; }

                Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

                PlayRefractionSound();
                TriggerCameraShake(0.20f, 0.16f);

                ShowDebugHitboxWindow(
                    transform.position, fwd, pullRange, 90f, synchronizedLaunchDur + 0.06f,
                    BossMeleeHitboxShape.Rectangle, pullWidth);

                // FASE 2: DISPARO SINCRONIZADO 1:1 — O BRAÇO ESTICA (1.0x -> 3.00x) E O CHICOTE SAI DA MÃO NO MESMO FRAME!
                tetherObj = new GameObject("VFX_ElasticPullTether");
                LineRenderer tetherLr = tetherObj.AddComponent<LineRenderer>();
                tetherLr.positionCount = 14;
                tetherLr.useWorldSpace = true;
                tetherLr.startWidth = 0.26f;
                tetherLr.endWidth = 0.15f;
                tetherLr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tetherLr.receiveShadows = false;
                if (sharedGrabLineMat != null) tetherLr.sharedMaterial = sharedGrabLineMat;
                tetherLr.startColor = new Color(0.20f, 0.96f, 1f, 0.98f);
                tetherLr.endColor = new Color(1f, 0.24f, 0.88f, 0.95f);

                activeTetherLr = tetherLr;
                isOrbChargingInHand = false;
                if (tipOrb != null) tipOrb.transform.localScale = Vector3.one * 0.72f;

                bool caughtPlayer = false;
                PlayerHealth caughtHealth = null;
                Rigidbody caughtRb = null;
                float extendElapsed = 0f;

                while (extendElapsed < synchronizedLaunchDur && !caughtPlayer)
                {
                    if (IsDead || IsStunned) yield break;
                    extendElapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(extendElapsed / synchronizedLaunchDur);
                    float eased = Mathf.Sin(t * Mathf.PI * 0.5f); // Mesma curva exata para braço E chicote!

                    // Braço estica de 1.0x -> grabArmStretchMultiplier (3.00x) apontado em linha reta para o peito do player!
                    currentAppliedStretch = Mathf.Lerp(1.0f, stretchMult, eased);
                    Vector3 farTarget = new Vector3(
                        transform.position.x + fwd.x * pullRange,
                        (playerTransform != null ? playerTransform.position.y : transform.position.y) + 1.12f,
                        transform.position.z + fwd.z * pullRange);

                    if (armStretch != null)
                    {
                        armStretch.SetArmAimTarget(grabUseRightArm, farTarget, 1.0f);
                        armStretch.SetManualStretch(grabUseRightArm, currentAppliedStretch);
                    }

                    Vector3 currentPalm = armStretch != null
                        ? armStretch.GetStretchedHandWorldPosition(grabUseRightArm)
                        : (transform.position + Vector3.up * 1.75f + fwd * 1.0f);

                    // A ponta do chicote sai DA PALMA DA MÃO em t=0 e alcança pullRange (14m) em t=1 junto com o braço!
                    liveTetherEndPoint = Vector3.Lerp(currentPalm, farTarget, eased);
                    liveTetherWavePhase = extendElapsed * 28f;
                    float currentLen = Vector3.Dot(Vector3.ProjectOnPlane(liveTetherEndPoint - transform.position, Vector3.up), fwd);
                    syncGrabVisualsPostStretch();

                    if (playerTransform != null)
                    {
                        Vector3 flatToP = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                        float fwdDist = Vector3.Dot(flatToP, fwd);
                        float sideDist = Mathf.Abs(Vector3.Dot(flatToP, right));
                        float heightDiff = Mathf.Abs(playerTransform.position.y - transform.position.y);

                        if (fwdDist >= 0.6f && fwdDist <= currentLen + 0.6f && sideDist <= pullHalfWidth && heightDiff <= 2.6f)
                        {
                            PlayerHealth ph = playerTransform.GetComponent<PlayerHealth>();
                            if (ph == null) ph = playerTransform.GetComponentInParent<PlayerHealth>();
                            if (ph != null && !ph.isInvulnerable)
                            {
                                caughtPlayer = true;
                                caughtHealth = ph;
                                caughtRb = playerTransform.GetComponent<Rigidbody>();
                                if (caughtRb == null) caughtRb = playerTransform.GetComponentInParent<Rigidbody>();
                            }
                        }
                    }
                    yield return null;
                }

                // 3A. ACERTOU O PLAYER -> PUXÃO EM CÂMERA LENTA DRAMÁTICA (COM O BRAÇO RECOLHENDO 1:1!) -> SWIPE OU GIRO 360°!
                if (caughtPlayer && caughtHealth != null && playerTransform != null)
                {
                    caughtHealth.TakeDamage(16, gameObject);
                    PlaySuperAttack360Sound();
                    VFXManager.Play(VFXType.ImpactFrame, playerTransform.position + Vector3.up * 1.1f, Quaternion.identity);
                    VFXManager.Play(VFXType.ImpactEyeCandy, playerTransform.position + Vector3.up * 1.1f, Quaternion.identity);
                    TriggerCameraShake(0.36f, 0.30f);

                    Vector3 grabStart = playerTransform.position;
                    Vector3 rawPullDest = transform.position + fwd * 2.90f;
                    Vector3 pullDest = ResolveGroundPosition(rawPullDest, grabStart.y);
                    if (NavMesh.SamplePosition(pullDest, out NavMeshHit navDest, 3.5f, NavMesh.AllAreas))
                    {
                        pullDest = new Vector3(navDest.position.x, grabStart.y, navDest.position.z);
                    }

                    // Câmera lenta cinematográfica no puxão para você VER o jogador sendo arrastado de fato pela arena!
                    float pullDist = Vector3.Distance(
                        new Vector3(grabStart.x, 0f, grabStart.z),
                        new Vector3(pullDest.x, 0f, pullDest.z));
                    float pullDurRealtime = Mathf.Clamp(0.56f + pullDist * 0.022f, 0.60f, 0.96f);

                    if (Time.timeScale >= 0.85f)
                    {
                        prevTimeScaleBeforePullSlowMo = Time.timeScale;
                        pullSlowMoActive = true;
                        Time.timeScale = 0.45f;
                        Time.fixedDeltaTime = 0.02f * Time.timeScale;
                    }

                    // Segura a pose de agarrão do Boss em câmera lenta enquanto o braço esticado puxa de volta!
                    if (animator != null) animator.speed = 0.22f;

                    float pullElapsedRealtime = 0f;
                    float nextDragFxAt = 0.12f;
                    float startPullStretch = currentAppliedStretch;
                    float livePullPeakMult = Mathf.Clamp(grabArmStretchMultiplier, 1.0f, 8.0f);
                    while (pullElapsedRealtime < pullDurRealtime)
                    {
                        if (IsDead || IsStunned || playerTransform == null) break;
                        // Se o jogador der Dash / ficar invulnerável durante o puxão, consegue escapar!
                        if (caughtHealth != null && caughtHealth.isInvulnerable) break;
                        if (Time.timeScale <= 0.001f) { yield return null; continue; }

                        pullElapsedRealtime += Time.unscaledDeltaTime;
                        float rawPt = Mathf.Clamp01(pullElapsedRealtime / pullDurRealtime);
                        // Curva pesada: começa devagar (tensão do puxão) e acelera trazendo o player pra perto do Boss!
                        float pt = Mathf.SmoothStep(0f, 1f, Mathf.Pow(rawPt, 1.15f));

                        // Suaviza o retorno do slow-motion nos últimos 30% do trajeto
                        if (pullSlowMoActive && Time.timeScale > 0.001f)
                        {
                            float ts = rawPt < 0.70f
                                ? 0.45f
                                : Mathf.Lerp(0.45f, prevTimeScaleBeforePullSlowMo, (rawPt - 0.70f) / 0.30f);
                            Time.timeScale = ts;
                            Time.fixedDeltaTime = 0.02f * ts;
                        }

                        // Completa suavemente até o pico (se ainda estava esticando) e recolhe 1:1 mirando no peito do player!
                        if (armStretch != null)
                        {
                            float curArmStretch = rawPt < 0.18f
                                ? Mathf.Lerp(startPullStretch, livePullPeakMult, rawPt / 0.18f)
                                : Mathf.Lerp(livePullPeakMult, 1.0f, (rawPt - 0.18f) / 0.82f);
                            currentAppliedStretch = curArmStretch;
                            armStretch.SetManualStretch(grabUseRightArm, curArmStretch);
                            float pullAimW = rawPt < 0.80f ? 1.0f : Mathf.Lerp(1.0f, 0f, (rawPt - 0.80f) / 0.20f);
                            armStretch.SetArmAimTarget(grabUseRightArm, Vector3.Lerp(grabStart, pullDest, pt) + Vector3.up * 1.10f, pullAimW);
                        }

                        Vector3 nextPlayerPos = Vector3.Lerp(grabStart, pullDest, pt);
                        nextPlayerPos.y = grabStart.y;

                        if (caughtRb != null && !caughtRb.isKinematic)
                        {
                            caughtRb.linearVelocity = Vector3.zero;
                            caughtRb.MovePosition(nextPlayerPos);
                        }
                        else
                        {
                            playerTransform.position = nextPlayerPos;
                        }

                        // Faíscas no chão acompanhando o arrasto em câmera lenta
                        if (pullElapsedRealtime >= nextDragFxAt)
                        {
                            nextDragFxAt += 0.14f;
                            VFXManager.Play(VFXType.ImpactEyeCandy, nextPlayerPos + Vector3.up * 0.25f, Quaternion.identity);
                        }

                        liveTetherEndPoint = nextPlayerPos + Vector3.up * 1.10f;
                        liveTetherWavePhase = pullElapsedRealtime * 22f;
                        yield return null;
                    }

                    // Restaura o timeScale imediatamente ao concluir a puxada
                    if (pullSlowMoActive)
                    {
                        if (Time.timeScale > 0.001f)
                        {
                            Time.timeScale = prevTimeScaleBeforePullSlowMo;
                            Time.fixedDeltaTime = 0.02f * prevTimeScaleBeforePullSlowMo;
                        }
                        pullSlowMoActive = false;
                    }
                    if (armStretch != null) armStretch.ClearManualStretch(grabUseRightArm);

                    activeTetherLr = null;
                    activeTipOrbTf = null;
                    if (tetherObj != null) { Destroy(tetherObj); tetherObj = null; }
                    if (tipOrb != null) { Destroy(tipOrb); tipOrb = null; }

                    if (showDebugLog) Debug.Log("[BossController] 🪝 Fase 2 — Puxão Elástico em câmera lenta CONECTOU! Emendando golpe corpo a corpo!");

                    if (!IsDead && !IsStunned)
                    {
                        // Libera flags de cast e encadeia IMEDIATAMENTE num Swipe ou Giro 360°!
                        if (animator != null) animator.speed = 1.0f;
                        isCastingSpell = false;
                        chainedFollowUp = true;

                        if (UnityEngine.Random.value < 0.50f)
                            activeActionCoroutine = StartCoroutine(BossSpin360Routine());
                        else
                            activeActionCoroutine = StartCoroutine(PerformMeleeAttack("bossSwipe"));
                        yield break;
                    }
                }
                else
                {
                    // 3B. ERROU O PUXÃO -> RETRÁI O CHICOTE E O BRAÇO JUNTOS (1:1!) + JANELA LIMPA DE PUNIÇÃO (0.55s)!
                    float retractDur = 0.28f;
                    float retElapsed = 0f;
                    float startRetractStretch = currentAppliedStretch;
                    Vector3 retractStartTip = liveTetherEndPoint;
                    while (retElapsed < retractDur)
                    {
                        if (IsDead || IsStunned) yield break;
                        retElapsed += Time.deltaTime;
                        float rt = Mathf.Clamp01(retElapsed / retractDur);
                        float easedRet = Mathf.SmoothStep(0f, 1f, rt);

                        if (armStretch != null)
                        {
                            currentAppliedStretch = Mathf.Lerp(startRetractStretch, 1.0f, easedRet);
                            armStretch.SetManualStretch(grabUseRightArm, currentAppliedStretch);
                            armStretch.SetArmAimTarget(grabUseRightArm, retractStartTip, 1.0f - easedRet);
                        }

                        Vector3 currentPalm = armStretch != null
                            ? armStretch.GetStretchedHandWorldPosition(grabUseRightArm)
                            : (transform.position + Vector3.up * 1.75f + fwd * 1.0f);
                        liveTetherEndPoint = Vector3.Lerp(retractStartTip, currentPalm, easedRet);
                        liveTetherWavePhase = retElapsed * 20f;
                        yield return null;
                    }

                    if (armStretch != null) armStretch.ClearManualStretch(grabUseRightArm);
                    activeTetherLr = null;
                    activeTipOrbTf = null;
                    if (tetherObj != null) { Destroy(tetherObj); tetherObj = null; }
                    if (tipOrb != null) { Destroy(tipOrb); tipOrb = null; }

                    isRecovering = true;
                    yield return new WaitForSeconds(0.55f);
                }
            }
            finally
            {
                if (armStretch != null)
                {
                    armStretch.OnPostStretchLateUpdate -= syncGrabVisualsPostStretch;
                    armStretch.ClearManualStretch(grabUseRightArm);
                    armStretch.ClearArmAimTarget(grabUseRightArm);
                }
                if (pullSlowMoActive && Time.timeScale > 0.001f)
                {
                    Time.timeScale = prevTimeScaleBeforePullSlowMo;
                    Time.fixedDeltaTime = 0.02f * prevTimeScaleBeforePullSlowMo;
                }
            }
        }
        finally
        {
            EndDebugAttackTracking();
            if (sightLine != null) Destroy(sightLine);
            if (tetherObj != null) Destroy(tetherObj);
            if (tipOrb != null) Destroy(tipOrb);

            if (!chainedFollowUp)
            {
                if (animator != null) animator.speed = 1.0f;
                isRecovering = false;
                isCastingSpell = false;
                activeActionCoroutine = null;

                meleeTimer = 1.15f;
                globalActionCooldownEndTime = Time.time + 1.05f;

                if (agent != null && agent.enabled)
                {
                    agent.updateRotation = true;
                    if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                        agent.isStopped = false;
                }
            }
        }
    }

    private static void UpdateElasticTetherVisual(LineRenderer lr, Transform tipTransform, Vector3 startPos, Vector3 endPos, float wavePhase)
    {
        if (lr == null) return;
        int count = lr.positionCount;
        Vector3 dir = endPos - startPos;
        float len = dir.magnitude;
        Vector3 side = len > 0.01f ? Vector3.Cross(Vector3.up, dir / len).normalized : Vector3.right;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            Vector3 p = Vector3.Lerp(startPos, endPos, t);
            float amp = Mathf.Sin(t * Mathf.PI) * 0.16f;
            float wave = Mathf.Sin(t * 14f - wavePhase) * amp;
            p += side * wave;
            lr.SetPosition(i, p);
        }

        if (tipTransform != null)
        {
            tipTransform.position = endPos;
        }
    }

    private void EnsureStarSpikeVisualCache()
    {
        if (cachedStarSpikeMesh != null) return;

#if UNITY_EDITOR
        if (starSpikeSourcePrefab == null)
        {
            starSpikeSourcePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enemies/ShardSwarm/Star.prefab");
        }
#endif
        if (starSpikeSourcePrefab == null)
        {
            starSpikeSourcePrefab = Resources.Load<GameObject>("Star") ?? Resources.Load<GameObject>("Enemies/ShardSwarm/Star");
        }

        if (starSpikeSourcePrefab != null)
        {
            foreach (Transform t in starSpikeSourcePrefab.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();
                if (cachedStarSpikeMesh == null && n.StartsWith("pontas"))
                {
                    MeshFilter mf = t.GetComponent<MeshFilter>();
                    MeshRenderer mr = t.GetComponent<MeshRenderer>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        cachedStarSpikeMesh = mf.sharedMesh;
                        cachedStarSpikeBaseScale = t.lossyScale;
                        if (mr != null && mr.sharedMaterials != null && mr.sharedMaterials.Length > 0)
                            cachedStarSpikeMaterials = mr.sharedMaterials;
                    }
                }
                else if (cachedStarTrailPrefabChild == null && n.Contains("trail"))
                {
                    if (t.GetComponent<ParticleSystem>() != null)
                        cachedStarTrailPrefabChild = t.gameObject;
                }
            }
        }
    }

    /// <summary>
    /// Instancia uma ponta real do Star.prefab normalizada pelos Bounds reais da malha (~1.35m de comprimento),
    /// garantindo tamanho elegante e nunca gigante (corrige a escala 100x do FBX!).
    /// </summary>
    private GameObject CreateNormalizedStarCrystalObject(Vector3 spawnPos, Vector3 forwardDir)
    {
        GameObject lance = new GameObject("Boss_StarCrystalSpike");
        lance.transform.position = spawnPos;
        lance.transform.rotation = Quaternion.LookRotation(forwardDir.sqrMagnitude > 0.01f ? forwardDir.normalized : Vector3.forward, Vector3.up);

        if (cachedStarSpikeMesh != null)
        {
            GameObject visual = new GameObject("StarSpikeMesh");
            visual.transform.SetParent(lance.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;

            // Normaliza pelos Bounds reais da malha para ter EXATAMENTE starBarrageCrystalLength (padrão 0.85m, calibrável no Inspector!)
            Vector3 bSize = cachedStarSpikeMesh.bounds.size;
            float maxAxis = Mathf.Max(bSize.x, Mathf.Max(bSize.y, bSize.z));
            float targetLen = Mathf.Clamp(starBarrageCrystalLength, 0.35f, 2.0f);
            float normScale = (maxAxis > 0.0001f) ? (targetLen / maxAxis) : 0.00035f;
            visual.transform.localScale = new Vector3(normScale, normScale, normScale);

            MeshFilter mf = visual.AddComponent<MeshFilter>();
            mf.sharedMesh = cachedStarSpikeMesh;
            MeshRenderer mr = visual.AddComponent<MeshRenderer>();
            if (cachedStarSpikeMaterials != null && cachedStarSpikeMaterials.Length > 0)
                mr.sharedMaterials = cachedStarSpikeMaterials;
        }
        else if (wideSpinhoPrefab != null)
        {
            GameObject visual = Instantiate(wideSpinhoPrefab, lance.transform);
            DisableCollidersInHierarchy(visual);
            SpikeDamageDealer[] d = visual.GetComponentsInChildren<SpikeDamageDealer>(true);
            for (int i = 0; i < d.Length; i++) if (d[i] != null) d[i].enabled = false;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            visual.transform.localScale = Vector3.one * 0.42f;
        }

        return lance;
    }

    private void ActivateStarCrystalProjectile(GameObject lance, Vector3 initialDir, Transform target, Vector3 randomAimOffset)
    {
        if (lance == null) return;

        // Mesmo VFX de partículas Trails da Estrela (Star.prefab)!
        if (cachedStarTrailPrefabChild != null)
        {
            GameObject trailVfx = Instantiate(cachedStarTrailPrefabChild, lance.transform);
            trailVfx.transform.localPosition = Vector3.zero;
            trailVfx.transform.localRotation = Quaternion.identity;
            trailVfx.transform.localScale = Vector3.one * 0.05f;
            trailVfx.SetActive(true);
            foreach (var ps in trailVfx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                ps.Play(true);
            }
        }

        SphereCollider col = lance.AddComponent<SphereCollider>();
        col.isTrigger = true;
        col.radius = 0.48f;

        Rigidbody rb = lance.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = false;

        CrystalSpikeProjectile proj = lance.AddComponent<CrystalSpikeProjectile>();
        proj.owner = gameObject;
        proj.damage = 18;
        proj.emitStarElectricTrail = true;
        proj.electricTrailDuration = 1.5f;
        proj.LaunchCurved(initialDir, target, randomAimOffset, speed: 18.5f, lifetime: 3.8f, flareTime: 0.22f, homingDuration: 0.65f, turnDegPerSec: 58f);
    }

    private float ConsumePhase3TauntSpeedBonus()
    {
        if (phase3TauntEnrageCharges > 0)
        {
            phase3TauntEnrageCharges--;
            return 1.18f;
        }
        return 1.0f;
    }

    private void TriggerPhase3ArmStretchByMode(BossArmStretch armStretch, int armMode, float multiplier, float duration, float delay)
    {
        if (armStretch == null) return;
        bool useRight = (armMode == 0 || armMode == 2);
        bool useLeft = (armMode == 1 || armMode == 2);
        armStretch.TriggerCustomStretch(
            stretchRight: useRight,
            stretchLeft: useLeft,
            multiplier: multiplier,
            duration: duration,
            delay: delay);
    }

    private void EnablePhase3HandTrailByMode(int armMode)
    {
        if ((armMode == 0 || armMode == 2) && rightHandHitbox != null)
            rightHandHitbox.OnAnimationEvent_EnableTrailOnly();
        if ((armMode == 1 || armMode == 2) && leftHandHitbox != null)
            leftHandHitbox.OnAnimationEvent_EnableTrailOnly();
    }

    private void EnablePhase3HandHitboxByMode(int armMode, float duration, int dmg, float pushForce, float reach, float halfAngle, BossMeleeHitboxShape shape, float rectWidth)
    {
        bool activatedAny = false;
        if ((armMode == 0 || armMode == 2) && rightHandHitbox != null)
        {
            rightHandHitbox.EnableHitbox(duration, dmg, pushForce, reach, halfAngle, shape, rectWidth);
            activatedAny = true;
        }
        if ((armMode == 1 || armMode == 2) && leftHandHitbox != null)
        {
            leftHandHitbox.EnableHitbox(duration, dmg, pushForce, reach, halfAngle, shape, rectWidth);
            activatedAny = true;
        }
        if (!activatedAny)
        {
            EnableMeleeHitboxBothHands(duration, dmg, pushForce);
        }
    }

    /// <summary>
    /// VFX exclusivo do Uppercut Linear da Fase 3: rasgo/onda de impacto melee puro no solo (sem ácido!).
    /// </summary>
    private void SpawnPhase3UppercutSlamVFX(Vector3 origin, Vector3 forward, float range, float width)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = transform.forward;
        forward.Normalize();

        Vector3 groundOrigin = ResolveGroundPosition(origin, origin.y);
        int bursts = Mathf.Clamp(Mathf.RoundToInt(range / 2.4f), 2, 5);
        for (int i = 0; i < bursts; i++)
        {
            float dist = Mathf.Lerp(1.8f, Mathf.Max(2.2f, range - 0.6f), bursts == 1 ? 0.5f : i / (float)(bursts - 1));
            Vector3 pt = ResolveGroundPosition(groundOrigin + forward * dist, groundOrigin.y);
            VFX_BossShockwave.CriarEfeitoOndaDeChoque(
                pt + Vector3.up * 0.08f,
                Mathf.Clamp(width * 0.52f, 1.0f, 2.1f),
                new Color(0.85f, 0.95f, 0.72f, 0.85f),
                new Color(0.32f, 0.55f, 0.26f, 0f),
                0.24f,
                0.45f);
        }

        // Linha brilhante de rasgo físico no solo (material compartilhado — zero vazamento!)
        GameObject slashGo = new GameObject("VFX_Phase3UppercutRupture");
        LineRenderer lr = slashGo.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.startWidth = Mathf.Clamp(width * 0.36f, 0.5f, 1.3f);
        lr.endWidth = Mathf.Clamp(width * 0.55f, 0.8f, 1.8f);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material sharedLineMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedLineMat != null) lr.sharedMaterial = sharedLineMat;
        lr.startColor = new Color(0.95f, 1f, 0.82f, 0.88f);
        lr.endColor = new Color(0.45f, 0.85f, 0.42f, 0.0f);
        lr.SetPosition(0, groundOrigin + Vector3.up * 0.12f + forward * 0.9f);
        lr.SetPosition(1, groundOrigin + Vector3.up * 0.12f + forward * range);
        Destroy(slashGo, 0.32f);
    }

    /// <summary>
    /// Fase 3 — Chicote Baixo Solo (Attack_Low — 100% calibrável e escalonado com effectiveAnimSpeed!).
    /// </summary>
    private IEnumerator Phase3LowAttackSoloRoutine()
    {
        if (!CanInitiateAction) yield break;

        isAttacking = true;
        isSprinting = false;
        BeginDebugAttackTracking("Fase 3: Low Attack");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        float effectiveAnimSpeed = Mathf.Clamp(p3LowAnimSpeed * (phase3FrenzyActivated ? 1.12f : 1.0f) * ConsumePhase3TauntSpeedBonus(), 0.45f, 2.2f);
        float timeScaleInv = 1f / Mathf.Max(0.45f, effectiveAnimSpeed);
        if (animator != null)
        {
            animator.speed = effectiveAnimSpeed;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            animator.ResetTrigger("bossUpAttack");
            animator.ResetTrigger("bossLowAttack");
            animator.SetTrigger("bossLowAttack");
            animator.Play("Attack_Low", 0, 0f);
        }

        int baseDmg = phaseConfig != null ? phaseConfig.baseMeleeDamage + 2 : 30;
        BossArmStretch armStretch = cachedArmStretch != null ? cachedArmStretch : (GetComponent<BossArmStretch>() ?? GetComponentInChildren<BossArmStretch>());

        try
        {
            float scaledStretchDelay = p3LowArmStretchDelay * timeScaleInv;
            float scaledStretchDur = p3LowArmStretchDuration * timeScaleInv;
            float scaledHitboxDur = p3LowHitboxDuration * timeScaleInv;
            TriggerPhase3ArmStretchByMode(armStretch, p3LowStretchArmMode, p3LowArmStretchMultiplier, scaledStretchDur, scaledStretchDelay);
            if (bossAudio != null) bossAudio.PlayAttackSwing("bossLowAttack");

            float windup = Mathf.Max(0.08f, p3LowVfxAndHitboxDelay * timeScaleInv);
            float trailDelay = Mathf.Max(0f, scaledStretchDelay - 0.06f);
            float e = 0f;
            bool trailLit = false;
            while (e < windup)
            {
                if (IsDead || IsStunned) yield break;
                e += Time.deltaTime;
                if (e <= Mathf.Min(0.32f, windup * 0.48f)) HandleRotationSmooth(turnSmoothSpeed * 1.5f);
                if (!trailLit && e >= trailDelay)
                {
                    trailLit = true;
                    EnablePhase3HandTrailByMode(p3LowStretchArmMode);
                }
                yield return null;
            }

            Vector3 vfxFront = transform.position + transform.forward * Mathf.Clamp(p3LowHitRange * 0.42f, 2.0f, 3.8f) + Vector3.up * 1.15f;
            VFXManager.Play(VFXType.BossSwipeImpact, vfxFront, Quaternion.LookRotation(transform.forward, Vector3.up));
            SpawnBossMeleeArcVFX(p3LowHitRange, p3LowHitHalfAngle * 2f, new Color(0.22f, 1f, 0.42f, 0.96f));
            EnablePhase3HandHitboxByMode(p3LowStretchArmMode, scaledHitboxDur, baseDmg, 15f, p3LowHitRange, p3LowHitHalfAngle, p3LowHitboxShape, p3LowRectWidth);

            ShowDebugHitboxWindow(ResolveGroundPosition(transform.position, transform.position.y), transform.forward, p3LowHitRange, p3LowHitHalfAngle * 2f, scaledHitboxDur, p3LowHitboxShape, p3LowRectWidth);
            TriggerCameraShake(0.24f, 0.15f);

            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("Attack_Low", 2.65f * timeScaleInv));
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            DesativarTodosOsTrails();
            isRecovering = false;
            isAttacking = false;
            activeActionCoroutine = null;

            SetAttackRecovery(phase3FrenzyActivated ? 0.95f : 1.15f, canChain: true);

            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    /// <summary>
    /// Fase 3 — Uppercut Elástico Linear Solo (Attack_Uppercut — 100% calibrável, melee puro sem ácido!).
    /// </summary>
    private IEnumerator Phase3UppercutSoloRoutine()
    {
        if (!CanInitiateAction) yield break;

        isAttacking = true;
        isSprinting = false;
        BeginDebugAttackTracking("Fase 3: Uppercut");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        float effectiveAnimSpeed = Mathf.Clamp(p3UpAnimSpeed * (phase3FrenzyActivated ? 1.12f : 1.0f) * ConsumePhase3TauntSpeedBonus(), 0.45f, 2.2f);
        float timeScaleInv = 1f / Mathf.Max(0.45f, effectiveAnimSpeed);
        if (animator != null)
        {
            animator.speed = effectiveAnimSpeed;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            animator.ResetTrigger("bossLowAttack");
            animator.ResetTrigger("bossUpAttack");
            animator.SetTrigger("bossUpAttack");
            animator.Play("Attack_Uppercut", 0, 0f);
        }

        int baseDmg = phaseConfig != null ? phaseConfig.baseMeleeDamage + 8 : 36;
        BossArmStretch armStretch = cachedArmStretch != null ? cachedArmStretch : (GetComponent<BossArmStretch>() ?? GetComponentInChildren<BossArmStretch>());

        try
        {
            float scaledStretchDelay = p3UpArmStretchDelay * timeScaleInv;
            float scaledStretchDur = p3UpArmStretchDuration * timeScaleInv;
            float scaledHitboxDur = p3UpHitboxDuration * timeScaleInv;
            TriggerPhase3ArmStretchByMode(armStretch, p3UpStretchArmMode, p3UpArmStretchMultiplier, scaledStretchDur, scaledStretchDelay);
            if (bossAudio != null) bossAudio.PlayAttackSwing("bossUpAttack");

            Vector3 lockedFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float windup = Mathf.Max(0.08f, p3UpVfxAndHitboxDelay * timeScaleInv);
            float trailDelay = Mathf.Max(0f, scaledStretchDelay - 0.06f);
            float e = 0f;
            bool trailLit = false;
            while (e < windup)
            {
                if (IsDead || IsStunned) yield break;
                e += Time.deltaTime;
                if (e <= Mathf.Min(0.36f, windup * 0.45f))
                {
                    HandleRotationSmooth(turnSmoothSpeed * 1.5f);
                    lockedFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                }
                if (!trailLit && e >= trailDelay)
                {
                    trailLit = true;
                    EnablePhase3HandTrailByMode(p3UpStretchArmMode);
                }
                yield return null;
            }

            Vector3 vfxFront = transform.position + lockedFwd * Mathf.Clamp(p3UpHitRange * 0.40f, 2.4f, 4.2f) + Vector3.up * 1.35f;
            VFXManager.Play(VFXType.BossPunchImpact, vfxFront, Quaternion.LookRotation(lockedFwd, Vector3.up));
            if (p3UpHitboxShape == BossMeleeHitboxShape.Rectangle)
                SpawnPhase3UppercutSlamVFX(transform.position, lockedFwd, p3UpHitRange, p3UpRectWidth);
            else
                SpawnBossMeleeArcVFX(p3UpHitRange, p3UpHitHalfAngle * 2f, new Color(0.85f, 1f, 0.72f, 0.96f));

            EnablePhase3HandHitboxByMode(p3UpStretchArmMode, scaledHitboxDur, baseDmg, 18f, p3UpHitRange, p3UpHitHalfAngle, p3UpHitboxShape, p3UpRectWidth);

            ShowDebugHitboxWindow(ResolveGroundPosition(transform.position, transform.position.y), lockedFwd, p3UpHitRange, p3UpHitHalfAngle * 2f, scaledHitboxDur, p3UpHitboxShape, p3UpRectWidth);
            TriggerCameraShake(0.30f, 0.20f);

            // Uppercut é ataque corpo a corpo puro (sem ácido e sem hitstop no ar!)
            isRecovering = true;
            yield return StartCoroutine(WaitForAnimatorStateToFinish("Attack_Uppercut", 3.30f * timeScaleInv));
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            DesativarTodosOsTrails();
            isRecovering = false;
            isAttacking = false;
            activeActionCoroutine = null;

            SetAttackRecovery(phase3FrenzyActivated ? 1.05f : 1.30f, canChain: false);

            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }

    /// <summary>
    /// Fase 3 — Combo Elástico da Flor Tóxica (Attack_Low -> Attack_Uppercut 100% sincronizado com effectiveAnimSpeed!).
    /// </summary>
    private IEnumerator Phase3ElasticComboRoutine()
    {
        if (!CanInitiateAction) yield break;

        isAttacking = true;
        isExecutingCombo = true;
        isSprinting = false;
        BeginDebugAttackTracking("Fase 3: Combo Elástico");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        float tauntMult = ConsumePhase3TauntSpeedBonus();
        float lowAnimSpd = Mathf.Clamp(p3LowAnimSpeed * (phase3FrenzyActivated ? 1.12f : 1.0f) * tauntMult, 0.45f, 2.2f);
        float upAnimSpd = Mathf.Clamp(p3UpAnimSpeed * (phase3FrenzyActivated ? 1.12f : 1.0f) * tauntMult, 0.45f, 2.2f);
        float lowScaleInv = 1f / Mathf.Max(0.45f, lowAnimSpd);
        float upScaleInv = 1f / Mathf.Max(0.45f, upAnimSpd);
        if (animator != null)
        {
            animator.speed = lowAnimSpd;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
        }

        int baseDmg = phaseConfig != null ? phaseConfig.baseMeleeDamage : 28;
        BossArmStretch armStretch = cachedArmStretch != null ? cachedArmStretch : (GetComponent<BossArmStretch>() ?? GetComponentInChildren<BossArmStretch>());

        try
        {
            // === HIT 1: VARREDURA ELÁSTICA BAIXA (Attack_Low — calibrada e sincronizada com lowAnimSpd!) ===
            if (animator != null)
            {
                animator.ResetTrigger("bossUpAttack");
                animator.ResetTrigger("bossLowAttack");
                animator.SetTrigger("bossLowAttack");
                animator.Play("Attack_Low", 0, 0f);
            }
            float lowStretchDelay = p3LowArmStretchDelay * lowScaleInv;
            float lowStretchDur = p3LowArmStretchDuration * lowScaleInv;
            float lowHitboxDur = p3LowHitboxDuration * lowScaleInv;
            TriggerPhase3ArmStretchByMode(armStretch, p3LowStretchArmMode, p3LowArmStretchMultiplier, lowStretchDur, lowStretchDelay);
            if (bossAudio != null) bossAudio.PlayAttackSwing("bossLowAttack");

            float windup1 = Mathf.Max(0.08f, p3LowVfxAndHitboxDelay * lowScaleInv);
            float trail1 = Mathf.Max(0f, lowStretchDelay - 0.06f);
            float e1 = 0f;
            bool trail1Lit = false;
            while (e1 < windup1)
            {
                if (IsDead || IsStunned) yield break;
                e1 += Time.deltaTime;
                if (e1 <= Mathf.Min(0.32f, windup1 * 0.48f)) HandleRotationSmooth(turnSmoothSpeed * 1.45f);
                if (!trail1Lit && e1 >= trail1)
                {
                    trail1Lit = true;
                    EnablePhase3HandTrailByMode(p3LowStretchArmMode);
                }
                yield return null;
            }

            Vector3 vfx1 = transform.position + transform.forward * Mathf.Clamp(p3LowHitRange * 0.42f, 2.0f, 3.8f) + Vector3.up * 1.15f;
            VFXManager.Play(VFXType.BossSwipeImpact, vfx1, Quaternion.LookRotation(transform.forward, Vector3.up));
            SpawnBossMeleeArcVFX(p3LowHitRange, p3LowHitHalfAngle * 2f, new Color(0.22f, 1f, 0.42f, 0.96f));
            EnablePhase3HandHitboxByMode(p3LowStretchArmMode, lowHitboxDur, baseDmg, 14f, p3LowHitRange, p3LowHitHalfAngle, p3LowHitboxShape, p3LowRectWidth);
            ShowDebugHitboxWindow(ResolveGroundPosition(transform.position, transform.position.y), transform.forward, p3LowHitRange, p3LowHitHalfAngle * 2f, lowHitboxDur, p3LowHitboxShape, p3LowRectWidth);
            TriggerCameraShake(0.22f, 0.14f);

            float beat = 0f;
            float beatDur = phase3FrenzyActivated ? 0.38f : 0.48f;
            while (beat < beatDur)
            {
                if (IsDead || IsStunned) yield break;
                beat += Time.deltaTime;
                if (beat > 0.16f) HandleRotationSmooth(turnSmoothSpeed * 1.4f);
                yield return null;
            }

            float distAfterHit1 = playerTransform != null
                ? Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), new Vector3(playerTransform.position.x, 0f, playerTransform.position.z))
                : 99f;

            if (distAfterHit1 <= p3UpHitRange && !IsDead && !IsStunned)
            {
                // === HIT 2: UPPERCUT ELÁSTICO LINEAR (Attack_Uppercut — melee puro sem ácido e sem hitstop no ar!) ===
                BeginDebugAttackTracking("Fase 3: Combo -> Uppercut");
                if (animator != null)
                {
                    animator.speed = upAnimSpd;
                    animator.ResetTrigger("bossLowAttack");
                    animator.ResetTrigger("bossUpAttack");
                    animator.SetTrigger("bossUpAttack");
                    animator.Play("Attack_Uppercut", 0, 0f);
                }
                float upStretchDelay = p3UpArmStretchDelay * upScaleInv;
                float upStretchDur = p3UpArmStretchDuration * upScaleInv;
                float upHitboxDur = p3UpHitboxDuration * upScaleInv;
                TriggerPhase3ArmStretchByMode(armStretch, p3UpStretchArmMode, p3UpArmStretchMultiplier, upStretchDur, upStretchDelay);
                if (bossAudio != null) bossAudio.PlayAttackSwing("bossUpAttack");

                Vector3 lockedFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                float windup2 = Mathf.Max(0.08f, p3UpVfxAndHitboxDelay * upScaleInv);
                float trail2 = Mathf.Max(0f, upStretchDelay - 0.06f);
                float e2 = 0f;
                bool trail2Lit = false;
                while (e2 < windup2)
                {
                    if (IsDead || IsStunned) yield break;
                    e2 += Time.deltaTime;
                    if (e2 <= Mathf.Min(0.36f, windup2 * 0.45f))
                    {
                        HandleRotationSmooth(turnSmoothSpeed * 1.45f);
                        lockedFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    }
                    if (!trail2Lit && e2 >= trail2)
                    {
                        trail2Lit = true;
                        EnablePhase3HandTrailByMode(p3UpStretchArmMode);
                    }
                    yield return null;
                }

                Vector3 vfx2 = transform.position + lockedFwd * Mathf.Clamp(p3UpHitRange * 0.40f, 2.4f, 4.2f) + Vector3.up * 1.35f;
                VFXManager.Play(VFXType.BossPunchImpact, vfx2, Quaternion.LookRotation(lockedFwd, Vector3.up));
                if (p3UpHitboxShape == BossMeleeHitboxShape.Rectangle)
                    SpawnPhase3UppercutSlamVFX(transform.position, lockedFwd, p3UpHitRange, p3UpRectWidth);
                else
                    SpawnBossMeleeArcVFX(p3UpHitRange, p3UpHitHalfAngle * 2f, new Color(0.85f, 1f, 0.72f, 0.96f));
                EnablePhase3HandHitboxByMode(p3UpStretchArmMode, upHitboxDur, baseDmg + 8, 18f, p3UpHitRange, p3UpHitHalfAngle, p3UpHitboxShape, p3UpRectWidth);
                ShowDebugHitboxWindow(ResolveGroundPosition(transform.position, transform.position.y), lockedFwd, p3UpHitRange, p3UpHitHalfAngle * 2f, upHitboxDur, p3UpHitboxShape, p3UpRectWidth);
                TriggerCameraShake(0.30f, 0.20f);

                // Uppercut do combo também é melee puro (sem ácido e sem hitstop no ar!)
                isRecovering = true;
                yield return StartCoroutine(WaitForAnimatorStateToFinish("Attack_Uppercut", 3.30f * upScaleInv));
            }
            else
            {
                isRecovering = true;
                yield return StartCoroutine(WaitForAnimatorStateToFinish("Attack_Low", 2.65f * lowScaleInv));
            }
        }
        finally
        {
            EndDebugAttackTracking();
            if (animator != null) animator.speed = 1.0f;
            DesativarTodosOsTrails();
            isRecovering = false;
            isAttacking = false;
            isExecutingCombo = false;
            activeActionCoroutine = null;

            SetAttackRecovery(phase3FrenzyActivated ? 1.10f : 1.35f, canChain: false);

            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && !OverrideMovement)
                    agent.isStopped = false;
            }
        }
    }
    // --------------------

    /// <summary>
    /// Chamado pelo BossAnimationEvents no GameObject do Animator.
    /// Aplica o deslocamento completo do Root Motion (passadas, socos, agachamentos/dobrar joelho),
    /// permitindo que o Boss se abaixe naturalmente sem que os pés flutuem no ar.
    /// </summary>
    public void OnChildAnimatorMove(Animator anim)
    {
        // Root Motion desativado permanentemente no Boss: impede qualquer deslizamento/andar durante Stomp e ataques!
        return;
    }

    [Header("🏃 Steering & Locomotion Easing")]
    [Tooltip("Velocidade de rotação suave em graus por segundo (Slerp Easing).")]
    public float turnSmoothSpeed = 10.0f;

    [Tooltip("Tempo de antecedência (em segundos) em que o Boss TRAVA o rastreamento antes do ataque (Tracking Cutoff). Ajustado para 0.25s para esquiva por reflexo justa.")]
    public float trackingCutoffWindow = 0.25f;

    private void HandleRotation()
    {
        if (playerTransform == null) return;

        Vector3 directionToPlayer = (playerTransform.position - transform.position).normalized;
        directionToPlayer.y = 0;

        if (directionToPlayer != Vector3.zero)
        {
            float rotSpeed = phaseConfig != null ? phaseConfig.rotationSpeed : 360f;
            Quaternion targetRotation = Quaternion.LookRotation(directionToPlayer);

            // Slerp Easing: Rotação suave e ágil que acompanha o jogador
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * turnSmoothSpeed);
        }
    }

    [Header("🎮 Game Feel & Combat Responsiveness")]
    [Tooltip("Duração do micro-freeze de impacto (Hitstop) ao acertar golpes pesados.")]
    public float defaultHitstopDuration = 0.06f;

    private Coroutine hitstopCoroutine;
    private float preHitstopAnimSpeed = 1.0f;
    private bool hasSavedPreHitstopAnimSpeed = false;
    private bool isRecovering = false;

    /// <summary>
    /// Dispara o efeito de Hitstop (Micro-Freeze) SOMENTE na animação do Boss, preservando a velocidade original
    /// (ex: Frenesi/Taunt/Burrow) e SEM congelar Time.timeScale (zero input lag nos controles do jogador!).
    /// </summary>
    public void TriggerHitstop(float duration = 0.05f)
    {
        if (animator == null || duration <= 0.005f) return;
        if (!hasSavedPreHitstopAnimSpeed)
        {
            preHitstopAnimSpeed = animator.speed > 0.05f ? animator.speed : 1.0f;
            hasSavedPreHitstopAnimSpeed = true;
        }
        if (hitstopCoroutine != null) StopCoroutine(hitstopCoroutine);
        hitstopCoroutine = StartCoroutine(HitstopRoutine(Mathf.Clamp(duration, 0.02f, 0.08f)));
    }

    private IEnumerator HitstopRoutine(float duration)
    {
        if (animator != null) animator.speed = 0.0f;
        yield return new WaitForSecondsRealtime(duration);
        if (animator != null)
        {
            animator.speed = hasSavedPreHitstopAnimSpeed ? preHitstopAnimSpeed : 1.0f;
        }
        hasSavedPreHitstopAnimSpeed = false;
        hitstopCoroutine = null;
    }

    /// <summary>
    /// Feedback visceral e pesado quando um golpe do Boss acerta o Player:
    /// shake forte de câmera + micro-hitstop apenas no Boss (Time.timeScale permanece 1.0 para ZERO input lag no player!).
    /// </summary>
    public void TriggerHeavyPlayerHitFeedback(float shakeDuration = 0.38f, float shakeIntensity = 0.30f, float hitstopSec = 0.045f)
    {
        TriggerCameraShake(shakeDuration, shakeIntensity);
        if (hitstopSec > 0.01f)
        {
            TriggerHitstop(hitstopSec);
        }
    }

    private void HandleRotationSmooth(float slerpSpeed = 10f)
    {
        if (playerTransform == null) return;

        Vector3 directionToPlayer = (playerTransform.position - transform.position).normalized;
        directionToPlayer.y = 0;

        if (directionToPlayer != Vector3.zero)
        {
            Quaternion targetRotation = Quaternion.LookRotation(directionToPlayer);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * slerpSpeed);
        }
    }

    [HideInInspector] public bool isCastingSpell = false;
    [HideInInspector] public bool isTeleporting = false;

    /// <summary>
    /// Trava de Fluxo de Animação: Garante que o Boss NUNCA sobreponha ataques, magias ou staggers!
    /// </summary>
    public bool CanInitiateAction => !isAttacking && !isCastingSpell && !isExecutingCombo && !isRecovering && !isTeleporting && !isInRefractionSequence && CurrentState != BossState.Stunned && CurrentState != BossState.Dead;

    /// <summary>
    /// Executa o Teleporte com Mímica do SharpBlur: Holograma de predição no destino, flash de VFX e ataque surpresa!
    /// </summary>
    public void TriggerSharpBlurTeleport()
    {
        if (playerTransform == null) playerTransform = FindPlayerTransform();
        if (playerTransform != null && !isTeleporting && !isAttacking && CanInitiateAction)
        {
            nextTeleportAllowedTime = Time.time + Mathf.Max(2.5f, teleportCooldown);
            activeActionCoroutine = StartCoroutine(SharpBlurTeleportRoutine());
        }
    }

    private IEnumerator SharpBlurTeleportRoutine(float orbitSide = 0f)
    {
        if (playerTransform == null || isTeleporting) yield break;

        isTeleporting = true;
        isSprinting = false;
        bool shouldChainMelee = false;

        try
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }

            // 1. Calcula a posição preditiva do player (mímica SharpBlur)
            Vector3 playerPos = playerTransform.position;
            Rigidbody playerRb = playerTransform.GetComponent<Rigidbody>() ?? playerTransform.GetComponentInParent<Rigidbody>();
            if (playerRb != null && teleportLeadPrediction > 0f)
            {
                playerPos += playerRb.linearVelocity * 0.25f * teleportLeadPrediction;
            }

            // 2. Calcula posição de reaparecimento ao redor do player
            Vector3 dirFromPlayer = (transform.position - playerPos).normalized;
            dirFromPlayer.y = 0f;
            if (dirFromPlayer == Vector3.zero) dirFromPlayer = -playerTransform.forward;

            Vector3 targetTeleportPos = playerPos + (dirFromPlayer * teleportDistanceOffset);
            // Intercepta pelo lado de fuga antes de criar o holograma. Não corrige a mira depois.
            if (orbitSide != 0f)
            {
                Vector3 tangent = Vector3.Cross(Vector3.up, -dirFromPlayer).normalized;
                Vector3 cutOff = playerPos + (dirFromPlayer + tangent * orbitSide * 1.6f).normalized * teleportDistanceOffset;
                if (NavMesh.SamplePosition(playerTransform.position, out NavMeshHit start, 1.5f, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(cutOff, out NavMeshHit end, 1.2f, NavMesh.AllAreas)
                    && !NavMesh.Raycast(start.position, end.position, out _, NavMesh.AllAreas))
                    targetTeleportPos = end.position;
            }

            // Snap seguro no NavMesh
            if (UnityEngine.AI.NavMesh.SamplePosition(targetTeleportPos, out UnityEngine.AI.NavMeshHit navHit, 5.0f, UnityEngine.AI.NavMesh.AllAreas))
            {
                targetTeleportPos = navHit.position;
            }

            Vector3 lookDir = (playerPos - targetTeleportPos).normalized;
            lookDir.y = 0f;
            Quaternion targetRot = (lookDir != Vector3.zero) ? Quaternion.LookRotation(lookDir) : transform.rotation;

            // 0. Pose breve de concentração antes de teleportar (telegraph claro de que o SharpBlur warp vai acontecer!)
            if (animator != null)
            {
                animator.speed = 1.15f;
                animator.SetBool("IsWalking", false);
                animator.SetBool("isSprinting", false);
                animator.SetFloat("Speed", 0f);
                if (animator.HasState(0, Animator.StringToHash("PowerUp")))
                    animator.Play("PowerUp", 0, 0f);
                else if (animator.HasState(0, Animator.StringToHash("SpellStunSimple")))
                    animator.Play("SpellStunSimple", 0, 0f);
            }
            PlayRefractionSound();

            // 3. Spawna o Holograma de Antecipação no destino
            float poseAndTelegraph = Mathf.Max(0.42f, teleportAnticipationTime);
            SpawnTeleportHologram(targetTeleportPos, targetRot, poseAndTelegraph);

            // VFX de partida (fumaça estilizada)
            VFXManager.Play(VFXType.WWExplosionVariant1, transform.position + Vector3.up * 0.5f, Quaternion.identity, 0.45f);

            if (showDebugLog) Debug.Log($"[BossController] ⚡ [SHARPBLUR TELEPORT] Pose + Holograma em {targetTeleportPos}. Teleportando em {poseAndTelegraph:F2}s -> Giro 360°!");

            // Aguarda a pose + antecipação do holograma
            yield return new WaitForSeconds(poseAndTelegraph);

            if (IsDead || IsStunned || CurrentPhase != 2) yield break;

            // 4. Warp / Teleporte instantâneo
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.Warp(targetTeleportPos);
            }
            else
            {
                transform.position = targetTeleportPos;
            }
            transform.rotation = targetRot;

            // VFX de chegada (fumaça estilizada + leve tremor)
            VFXManager.Play(VFXType.WWExplosionVariant1, targetTeleportPos + Vector3.up * 0.5f, Quaternion.identity, 0.6f);
            TriggerCameraShake(0.22f, 0.15f);

            shouldChainMelee = true;
        }
        finally
        {
            if (animator != null) animator.speed = 1.0f;
            isTeleporting = false;
            activeActionCoroutine = null;
        }

        // 5. Teleporte SharpBlur SEMPRE vem acompanhado do Giro 360° (como pedido!)
        if (shouldChainMelee && !IsDead && !IsStunned)
        {
            activeActionCoroutine = StartCoroutine(BossSpin360Routine());
        }
    }

    private void SpawnTeleportHologram(Vector3 futurePos, Quaternion futureRot, float lifetime)
    {
        EnsureHologramAssets();

        GameObject holoObj = null;
        if (teleportHologramPrefab != null)
        {
            holoObj = Instantiate(teleportHologramPrefab);
        }
        else
        {
            holoObj = new GameObject("Boss_DashHologram");
            holoObj.AddComponent<DashHologram>();
        }

        DashHologram holoScript = holoObj.GetComponent<DashHologram>() ?? holoObj.AddComponent<DashHologram>();
        if (holoScript != null && teleportHologramMaterial != null)
        {
            holoScript.Init(transform, futurePos, futureRot, lifetime, teleportHologramMaterial, teleportHologramAlpha);
        }
    }

    private void EnsureHologramAssets()
    {
#if UNITY_EDITOR
        if (teleportHologramPrefab == null)
        {
            teleportHologramPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Effects/prefabs/hologramPrefab.prefab");
        }
        if (teleportHologramMaterial == null)
        {
            teleportHologramMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Effects/shaders/hologramEffect/hologramMaterial.mat");
        }
#endif
        if (teleportHologramMaterial == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (sh != null)
            {
                teleportHologramMaterial = new Material(sh);
                teleportHologramMaterial.color = new Color(0.8f, 0.2f, 1.0f, teleportHologramAlpha);
            }
        }
    }

    private IEnumerator PerformMeleeAttack(string forcedTrigger = null, bool ignoreRefractionLock = false, float startNormalizedTime = 0f)
    {
        if (!ignoreRefractionLock && !CanInitiateAction) yield break;

        bool wasSprinting = isSprinting;
        isAttacking = true;
        isSprinting = false;
        float baseCooldown = phaseConfig != null ? phaseConfig.baseMeleeCooldown : 2.5f;
        float cooldown = IsInvisible ? (baseCooldown * 0.6f) : baseCooldown;
        meleeTimer = cooldown;

        // Se estiver invisível, revela temporariamente o Boss para a animação do ataque ser visível!
        BossPhase2_Refraction refractionComp = GetComponent<BossPhase2_Refraction>();
        if (refractionComp != null && IsInvisible)
        {
            refractionComp.SetTemporaryVisibility(true);
        }

        if (showDebugLog) Debug.Log("[BossController] 👊 ATAQUE DO BOSS — Executando golpe!");

        if (agent != null && agent.enabled)
        {
            agent.updateRotation = false;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        if (animator != null)
        {
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
        }

        string selectedTrigger = "bossSwipe";

        PlayerHealth targetHealth = playerTransform != null ? (playerTransform.GetComponent<PlayerHealth>() ?? playerTransform.GetComponentInParent<PlayerHealth>()) : null;
        bool isTargetStunned = (targetHealth != null && targetHealth.isStunned);

        // Define a lista de candidatos para o ataque
        List<string> candidateAttacks = new List<string>();

        if (CurrentPhase == 3)
        {
            // FASE 3: Apenas os 2 ataques Melee ativos (Ataque Básico Baixo e Ataque Baixo Uppercut)
            if (phase3MeleeAttackTriggers != null && phase3MeleeAttackTriggers.Length > 0)
            {
                candidateAttacks.AddRange(phase3MeleeAttackTriggers);
            }
            else
            {
                candidateAttacks.Add("bossLowAttack");
                candidateAttacks.Add("bossUpAttack");
            }
        }
        else if (isTargetStunned)
        {
            // Player atordoado: punição pesada com Stomp ou Punch
            candidateAttacks.Add("bossStomp");
            candidateAttacks.Add("bossPunch");
        }
        else if (wasSprinting)
        {
            // Chegando de Sprint em velocidade máxima: arsenal completo com variação rica
            candidateAttacks.Add("bossPunch");
            candidateAttacks.Add("bossSwipe");
            candidateAttacks.Add("bossStomp");
            candidateAttacks.Add("bossJumpAttack");
        }
        else if (animator != null && meleeAttackTriggers != null && meleeAttackTriggers.Length > 0)
        {
            candidateAttacks.AddRange(meleeAttackTriggers);
        }
        else
        {
            candidateAttacks.Add("bossSwipe");
            candidateAttacks.Add("bossPunch");
            candidateAttacks.Add("bossStomp");
            candidateAttacks.Add("bossJumpAttack");
        }

        // SISTEMA ANTI-REPETIÇÃO: Impede repetir o mesmo ataque consecutivamente (ex: Jump Attack 3x seguidas)
        if (candidateAttacks.Count > 1 && !string.IsNullOrEmpty(lastMeleeAttack))
        {
            candidateAttacks.RemoveAll(atk => atk == lastMeleeAttack);
            if (candidateAttacks.Count == 0)
            {
                if (CurrentPhase == 3)
                {
                    candidateAttacks.Add("bossLowAttack");
                    candidateAttacks.Add("bossUpAttack");
                }
                else
                {
                    candidateAttacks.Add("bossPunch");
                    candidateAttacks.Add("bossSwipe");
                }
            }
        }

        // Sorteia o ataque escolhido (ou usa o ataque selecionado pelo Diretor de Combate por distância!)
        selectedTrigger = !string.IsNullOrEmpty(forcedTrigger)
            ? forcedTrigger
            : candidateAttacks[UnityEngine.Random.Range(0, candidateAttacks.Count)];
        lastMeleeAttack = selectedTrigger;

        if (bossAudio != null) bossAudio.PlayAttackSwing(selectedTrigger);

        float clampedStartNorm = Mathf.Clamp(startNormalizedTime, 0f, 0.65f);
        BeginDebugAttackTracking(selectedTrigger);

        if (animator != null)
        {
            animator.speed = 1.0f;
            string stateName = selectedTrigger;
            if (selectedTrigger == "bossSwipe") stateName = "BossSwipe";
            else if (selectedTrigger == "bossPunch") stateName = "BossPunch";
            else if (selectedTrigger == "bossJumpAttack") stateName = "JumpAttack";
            else if (selectedTrigger == "bossStomp") stateName = "STOMP";
            else if (selectedTrigger == "bossLowAttack") stateName = "Attack_Low";
            else if (selectedTrigger == "bossUpAttack") stateName = "Attack_Uppercut";

            animator.ResetTrigger("bossSwipe");
            animator.ResetTrigger("bossPunch");
            animator.ResetTrigger("bossJumpAttack");
            animator.ResetTrigger("bossStomp");
            animator.ResetTrigger("bossLowAttack");
            animator.ResetTrigger("bossUpAttack");

            animator.SetTrigger(selectedTrigger);
            animator.Play(stateName, 0, clampedStartNorm);
        }

        // === 1. ANTICIPATION, SALTO PERSEGUIDOR & TRACKING CUTOFF ===
        // Swipe e Punch lêem 100% dos parâmetros manuais configuráveis no Inspector!
        float windUp = 0.45f;
        float recoveryWindow = 0.65f;
        float meleeTrailDelay = 0.0f;
        float estimatedClipSeconds = 1.6f;

        if (selectedTrigger == "bossStomp")
        {
            // STOMP acelerado (m_Speed: 0.95 -> clipe 1.70s / 0.95 = 1.79s): aviso ágil 0.76s
            windUp = 0.76f;
            recoveryWindow = 0.95f;
            estimatedClipSeconds = 1.79f;
        }
        else if (selectedTrigger == "bossJumpAttack")
        {
            windUp = 2.03f;
            recoveryWindow = 1.40f;
            estimatedClipSeconds = 3.67f;
        }
        else if (selectedTrigger == "bossPunch")
        {
            float punchSpd = Mathf.Max(0.2f, punchAnimSpeedWindup);
            windUp = Mathf.Max(0.08f, punchVfxAndHitboxDelay);
            recoveryWindow = Mathf.Max(0.10f, punchRecoveryWindow);
            meleeTrailDelay = Mathf.Max(0f, punchArmStretchDelay - 0.06f);
            estimatedClipSeconds = 2.667f / (1.20f * punchSpd);
            if (animator != null) animator.speed = punchSpd;
        }
        else if (selectedTrigger == "bossSwipe")
        {
            float swipeSpd = Mathf.Max(0.2f, swipeAnimSpeedWindup);
            windUp = Mathf.Max(0.08f, swipeVfxAndHitboxDelay);
            recoveryWindow = Mathf.Max(0.10f, swipeRecoveryWindow);
            meleeTrailDelay = Mathf.Max(0f, swipeArmStretchDelay - 0.06f);
            estimatedClipSeconds = 1.10f / (0.95f * swipeSpd);
            if (animator != null) animator.speed = swipeSpd;
        }
        else if (selectedTrigger == "bossLowAttack")
        {
            windUp = 0.55f;
            recoveryWindow = 1.25f;
            estimatedClipSeconds = 2.50f;
        }
        else if (selectedTrigger == "bossUpAttack")
        {
            windUp = 0.75f;
            recoveryWindow = 1.45f;
            estimatedClipSeconds = 3.17f;
        }

        // Quando o golpe continua de uma pose congelada da Caçada de Espelhos (~30%),
        // desconta proporcionalmente o trecho já percorrido mantendo reação justa (>= 0.22s)!
        float skippedSeconds = clampedStartNorm > 0.001f ? (clampedStartNorm * estimatedClipSeconds) : 0f;
        if (skippedSeconds > 0.001f)
        {
            windUp = Mathf.Max(selectedTrigger == "bossStomp" ? 0.30f : 0.22f, windUp - skippedSeconds);
            meleeTrailDelay = Mathf.Max(0f, meleeTrailDelay - skippedSeconds);
        }

        // Estiramento elástico contínuo de braço na Fase 2 (Swipe/Punch via Inspector) e Fase 3 (Low/Uppercut)!
        if (selectedTrigger == "bossUpAttack" || selectedTrigger == "bossLowAttack" || selectedTrigger == "bossSwipe" || selectedTrigger == "bossPunch")
        {
            BossArmStretch armStretch = GetComponent<BossArmStretch>();
            if (armStretch == null) armStretch = GetComponentInChildren<BossArmStretch>();
            if (armStretch != null)
            {
                if (selectedTrigger == "bossSwipe")
                {
                    armStretch.TriggerCustomStretch(
                        stretchRight: true,
                        stretchLeft: false,
                        multiplier: swipeArmStretchMultiplier,
                        duration: swipeArmStretchDuration,
                        delay: Mathf.Max(0f, swipeArmStretchDelay - skippedSeconds));
                }
                else if (selectedTrigger == "bossPunch")
                {
                    armStretch.TriggerCustomStretch(
                        stretchRight: false,
                        stretchLeft: true,
                        multiplier: punchArmStretchMultiplier,
                        duration: punchArmStretchDuration,
                        delay: Mathf.Max(0f, punchArmStretchDelay - skippedSeconds));
                }
                else
                {
                    armStretch.TriggerAttackStretch(selectedTrigger, isRightArm: true);
                }
            }
        }

        // Nunca encurta windUp de Stomp ou JumpAttack (para manter 100% de sincronia com animação e pouso no chão!)
        if (IsInvisible && clampedStartNorm <= 0.001f && selectedTrigger != "bossJumpAttack" && selectedTrigger != "bossStomp")
        {
            windUp *= 0.85f;
        }

        float elapsedWindUp = 0f;
        hasLockedStompPose = false;

        if (selectedTrigger == "bossJumpAttack")
        {
            // SALTO LIMPO NO AR -> POUSO GARANTIDO NO CHÃO REAL (nunca flutua em cima do VFX!)
            Vector3 startGroundPos = ResolveGroundPosition(transform.position, transform.position.y);
            Vector3 targetLandingPos = playerTransform != null
                ? ResolveGroundPosition(playerTransform.position, playerTransform.position.y)
                : ResolveGroundPosition(startGroundPos + transform.forward * 5f, startGroundPos.y);
            if (UnityEngine.AI.NavMesh.SamplePosition(targetLandingPos, out UnityEngine.AI.NavMeshHit navHit, 8.0f, UnityEngine.AI.NavMesh.AllAreas))
            {
                targetLandingPos = navHit.position;
            }

            // Mostra imediatamente o anel de perigo exato alinhado 1:1 com jumpAttackRadius (11.5m padrão)!
            float effectiveJumpRad = Mathf.Clamp(jumpAttackRadius, 5.0f, 18.0f);
            GameObject jumpRing = CreateGroundCircleTelegraph(targetLandingPos, effectiveJumpRad, new Color(1f, 0.22f, 0.58f, 0.88f));
            LineRenderer jumpRingLr = jumpRing != null ? jumpRing.GetComponent<LineRenderer>() : null;

            float leapTakeoff = 0.42f;
            float leapLand = 1.98f;
            float leapDuration = leapLand - leapTakeoff;

            if (agent != null && agent.enabled)
            {
                agent.updatePosition = false;
            }

            while (elapsedWindUp < windUp)
            {
                if (IsDead || IsStunned)
                {
                    isAirborneJumpAttack = false;
                    ClearActiveMeleeTelegraph();
                    break;
                }
                elapsedWindUp += Time.deltaTime;

                if (elapsedWindUp < leapTakeoff)
                {
                    isAirborneJumpAttack = false;
                    // Mira antes da decolagem e atualiza o anel no chão
                    if (playerTransform != null)
                    {
                        Vector3 desiredLand = ResolveGroundPosition(playerTransform.position, playerTransform.position.y);
                        if (UnityEngine.AI.NavMesh.SamplePosition(desiredLand, out UnityEngine.AI.NavMeshHit hit2, 8.0f, UnityEngine.AI.NavMesh.AllAreas))
                        {
                            targetLandingPos = hit2.position;
                        }
                        else
                        {
                            targetLandingPos = desiredLand;
                        }
                    }
                    if (jumpRing != null)
                        jumpRing.transform.position = new Vector3(targetLandingPos.x, targetLandingPos.y + 0.08f, targetLandingPos.z);

                    HandleRotationSmooth(turnSmoothSpeed * 1.8f);
                }
                else if (elapsedWindUp <= leapLand)
                {
                    isAirborneJumpAttack = true;
                    float leapProgress = Mathf.Clamp01((elapsedWindUp - leapTakeoff) / leapDuration);
                    float t = Mathf.SmoothStep(0f, 1f, leapProgress);
                    // Arco parabólico limpo (sobe 3.6m e desce suavemente até encostar 100% no chão)
                    float jumpHeight = Mathf.Sin(leapProgress * Mathf.PI) * 3.6f;
                    Vector3 horizPos = Vector3.Lerp(startGroundPos, targetLandingPos, t);
                    transform.position = new Vector3(horizPos.x, Mathf.Lerp(startGroundPos.y, targetLandingPos.y, t) + jumpHeight, horizPos.z);

                    // Pulsa o anel de perigo em branco/vermelho no final da queda para leitura perfeita!
                    if (jumpRingLr != null && leapProgress > 0.65f)
                    {
                        float pulse = (Mathf.Sin(elapsedWindUp * 32f) + 1f) * 0.5f;
                        Color c = Color.Lerp(new Color(1f, 0.22f, 0.58f, 0.92f), Color.white, pulse * 0.65f);
                        jumpRingLr.startColor = c;
                        jumpRingLr.endColor = c;
                    }
                }
                else
                {
                    isAirborneJumpAttack = false;
                    transform.position = targetLandingPos;
                }

                yield return null;
            }

            // Pouso firme no chão real ANTES de disparar o VFX!
            isAirborneJumpAttack = false;
            transform.position = targetLandingPos;
            if (agent != null && agent.enabled)
            {
                agent.Warp(targetLandingPos);
                agent.updatePosition = true;
            }
            ClearActiveMeleeTelegraph();
        }
        else if (selectedTrigger == "bossStomp")
        {
            // STOMP: trava 100% no ponto ideal logo no início! Sem andar e sem girar até o fim da animação + VFX!
            if (playerTransform != null)
            {
                Vector3 toPlayer = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
                if (toPlayer.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                }
            }

            lockedStompOrigin = ResolveGroundPosition(transform.position, transform.position.y);
            lockedStompForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (lockedStompForward.sqrMagnitude < 0.001f) lockedStompForward = Vector3.forward;
            hasLockedStompPose = true;

            // Cone de perigo no chão 1:1 com a hitbox real ampliada do Stomp (11.5m / 84°)
            GameObject stompCone = CreateGroundConeTelegraph(lockedStompOrigin, lockedStompForward, 11.5f, 84f, new Color(0.15f, 0.90f, 1f, 0.85f));
            LineRenderer stompConeLr = stompCone != null ? stompCone.GetComponent<LineRenderer>() : null;

            while (elapsedWindUp < windUp)
            {
                if (IsDead || IsStunned)
                {
                    ClearActiveMeleeTelegraph();
                    break;
                }
                elapsedWindUp += Time.deltaTime;

                if (stompConeLr != null && elapsedWindUp > windUp * 0.65f)
                {
                    float pulse = (Mathf.Sin(elapsedWindUp * 34f) + 1f) * 0.5f;
                    Color c = Color.Lerp(new Color(0.15f, 0.90f, 1f, 0.92f), Color.white, pulse * 0.65f);
                    stompConeLr.startColor = c;
                    stompConeLr.endColor = c;
                }
                yield return null;
            }
            ClearActiveMeleeTelegraph();
        }
        else
        {
            // SWIPE / PUNCH / FASE 3: sem cone enganoso no chão!
            // Mira só no comecinho, trava a direção e acende o trail exatamente em meleeTrailDelay (configurável no Inspector!).
            bool isSwipe = (selectedTrigger == "bossSwipe");
            bool isPunch = (selectedTrigger == "bossPunch");
            float maxTrackTime = isSwipe ? Mathf.Min(0.14f, windUp * 0.30f) : Mathf.Min(0.40f, windUp * 0.42f);
            bool trailTriggered = false;

            while (elapsedWindUp < windUp)
            {
                if (IsDead || IsStunned)
                {
                    ClearActiveMeleeTelegraph();
                    break;
                }
                elapsedWindUp += Time.deltaTime;

                if (!trailTriggered && elapsedWindUp >= meleeTrailDelay)
                {
                    trailTriggered = true;
                    if (isSwipe && rightHandHitbox != null) rightHandHitbox.OnAnimationEvent_EnableTrailOnly();
                    else if (isPunch && leftHandHitbox != null) leftHandHitbox.OnAnimationEvent_EnableTrailOnly();
                }

                if (elapsedWindUp <= maxTrackTime)
                {
                    HandleRotationSmooth(turnSmoothSpeed * 1.6f);
                }
                yield return null;
            }
        }

        if (IsDead || IsStunned)
        {
            ClearActiveMeleeTelegraph();
            isAttacking = false;
            isRecovering = false;
            hasLockedStompPose = false;
            activeActionCoroutine = null;
            if (agent != null && agent.enabled) agent.updateRotation = true;
            yield break;
        }

        // === 2. MOMENTO DO IMPACTO & HITSTOP ===
        bool isHeavyAttack = (selectedTrigger == "bossJumpAttack" || selectedTrigger == "bossStomp");
        if (isHeavyAttack)
        {
            if (selectedTrigger == "bossStomp")
            {
                AnimEvent_StompImpact();
            }
            else if (selectedTrigger == "bossJumpAttack")
            {
                AnimEvent_JumpImpact();
            }
        }
        else
        {
            if (animator != null)
            {
                animator.speed = (selectedTrigger == "bossPunch")
                    ? Mathf.Max(0.2f, punchAnimSpeedImpact)
                    : (selectedTrigger == "bossSwipe" ? Mathf.Max(0.2f, swipeAnimSpeedImpact) : 1.05f);
            }
            int dmg = phaseConfig != null ? phaseConfig.baseMeleeDamage : 35;
            Vector3 vfxFront = transform.position + transform.forward * 2.6f + Vector3.up * 1.35f;
            Quaternion vfxRot = Quaternion.LookRotation(transform.forward, Vector3.up);
            if (selectedTrigger == "bossSwipe" && rightHandHitbox != null)
            {
                VFXManager.Play(VFXType.BossSwipeImpact, vfxFront, vfxRot);
                SpawnBossMeleeArcVFX(swipeHitRange, swipeHitHalfAngle * 2f, new Color(1f, 0.32f, 0.65f, 0.94f));
                rightHandHitbox.EnableHitbox(swipeHitboxDuration, dmg, 14f, swipeHitRange, swipeHitHalfAngle, swipeHitboxShape, swipeRectWidth);
                ShowDebugHitboxWindow(ResolveGroundPosition(transform.position, transform.position.y), transform.forward, swipeHitRange, swipeHitHalfAngle * 2f, swipeHitboxDuration, swipeHitboxShape, swipeRectWidth);
            }
            else if (selectedTrigger == "bossPunch" && leftHandHitbox != null)
            {
                VFXManager.Play(VFXType.BossPunchImpact, vfxFront, vfxRot);
                SpawnBossMeleeArcVFX(punchHitRange, punchHitHalfAngle * 2f, new Color(0.28f, 0.92f, 1f, 0.96f));
                leftHandHitbox.EnableHitbox(punchHitboxDuration, dmg + 8, 17f, punchHitRange, punchHitHalfAngle, punchHitboxShape, punchRectWidth);
                ShowDebugHitboxWindow(ResolveGroundPosition(transform.position, transform.position.y), transform.forward, punchHitRange, punchHitHalfAngle * 2f, punchHitboxDuration, punchHitboxShape, punchRectWidth);
            }
            else
            {
                EnableMeleeHitboxBothHands(0.32f, dmg, 15f);
            }
        }

        TriggerCameraShake(0.25f, 0.15f);

        // === 3. RECOVERY FRAMES (Boss permanece 100% imóvel até o FIM REAL da animação!) ===
        isRecovering = true;
        float recoveryElapsed = 0f;

        while (recoveryElapsed < recoveryWindow)
        {
            if (IsDead || IsStunned) break;
            recoveryElapsed += Time.deltaTime;
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
            yield return null;
        }

        // Trava definitiva: espera o Animator terminar a animação atual e voltar para BossIdle antes de andar!
        if (!IsDead && !IsStunned)
        {
            string finishState = selectedTrigger == "bossStomp" ? "STOMP"
                : (selectedTrigger == "bossJumpAttack" ? "JumpAttack"
                : (selectedTrigger == "bossPunch" ? "BossPunch"
                : (selectedTrigger == "bossSwipe" ? "BossSwipe" : "")));
            yield return StartCoroutine(WaitForAnimatorStateToFinish(finishState, 2.2f));
        }

        EndDebugAttackTracking();
        isRecovering = false;
        isAttacking = false;
        hasLockedStompPose = false;
        ClearActiveMeleeTelegraph();
        activeActionCoroutine = null;

        if (!ignoreRefractionLock)
        {
            // Abertura justa pós-golpe
            float postCooldown = isHeavyAttack
                ? (CurrentPhase >= 3 ? 1.35f : 1.55f)
                : (CurrentPhase >= 3 ? 1.10f : 1.25f);
            meleeTimer = postCooldown;
            globalActionCooldownEndTime = Time.time + (postCooldown * 0.95f);

            // Restaura a invisibilidade se estiver na Fase 2
            if (refractionComp != null && IsInvisible)
            {
                refractionComp.SetTemporaryVisibility(false);
            }

            if (agent != null && agent.enabled)
            {
                agent.updateRotation = true;
                if (agent.isOnNavMesh && !IsStunned && !IsDead && CanInitiateAction && !OverrideMovement)
                {
                    agent.isStopped = false;
                    if (playerTransform != null)
                    {
                        agent.SetDestination(playerTransform.position);
                    }
                }
            }
        }
    }

    private void SpawnBossMeleeArcVFX(float radius, float totalAngleDeg, Color color)
    {
        StartCoroutine(BossMeleeArcRoutine(radius, totalAngleDeg, color));
    }

    private IEnumerator BossMeleeArcRoutine(float radius, float totalAngleDeg, Color color)
    {
        Vector3 origin = transform.position + Vector3.up * 1.35f;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        GameObject arcObj = new GameObject("VFX_BossMeleeSlashArc");
        arcObj.transform.position = origin;
        arcObj.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);

        LineRenderer lr = arcObj.AddComponent<LineRenderer>();
        const int segs = 16;
        lr.positionCount = segs + 1;
        lr.useWorldSpace = false;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material sharedConeMat = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (sharedConeMat != null) lr.sharedMaterial = sharedConeMat;

        float halfAngle = totalAngleDeg * 0.5f;
        float dur = 0.24f;
        float elapsed = 0f;
        while (elapsed < dur && arcObj != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            float curRadius = Mathf.Lerp(radius * 0.72f, radius, 1f - Mathf.Pow(1f - t, 2f));
            float width = Mathf.Lerp(0.55f, 0.04f, t);
            float alpha = Mathf.Lerp(color.a, 0f, t * t);

            lr.startWidth = width;
            lr.endWidth = width * 0.5f;
            Color c = new Color(color.r, color.g, color.b, alpha);
            lr.startColor = c;
            lr.endColor = new Color(1f, 1f, 1f, alpha * 0.85f);

            for (int i = 0; i <= segs; i++)
            {
                float frac = i / (float)segs;
                float ang = Mathf.Lerp(-halfAngle, halfAngle, frac) * Mathf.Deg2Rad;
                lr.SetPosition(i, new Vector3(Mathf.Sin(ang) * curRadius, 0f, Mathf.Cos(ang) * curRadius));
            }
            yield return null;
        }
        if (arcObj != null) Destroy(arcObj);
    }

    private IEnumerator DelayedArmStretch(BossArmStretch stretch, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (stretch != null) stretch.StretchRightArm();
    }

    // =====================================================
    // 🌱 FASE 3 - ATAQUES DO SERRALHA (CUSPE ÁCIDO & SALVA DE ESPINHOS)
    // =====================================================

    /// <summary>
    /// Dispara o ataque de Cuspe Ácido (Fase 3 - Desenvolvido pelo Serralha).
    /// </summary>
    public virtual void TriggerAcidSpit()
    {
        if (acidSpitSound != null) PlayAcidSpitSound();
        else if (bossAudio != null) bossAudio.PlayAcidSpit();
        if (animator != null)
        {
            animator.ResetTrigger("AcidSpit");
            animator.SetTrigger("AcidSpit");
        }
        OnAcidSpitTriggered?.Invoke();
        if (showDebugLog) Debug.Log("🧪 [BossController] Cuspe Ácido disparado (Hook Serralha)!");
    }

    /// <summary>
    /// Dispara a Salva de Espinhos (Fase 3 - Desenvolvido pelo Serralha).
    /// </summary>
    public virtual void TriggerThornVolley()
    {
        if (bossAudio != null) bossAudio.PlayThornVolley();
        if (animator != null)
        {
            animator.ResetTrigger("ThornVolley");
            animator.SetTrigger("ThornVolley");
        }
        OnThornVolleyTriggered?.Invoke();
        if (showDebugLog) Debug.Log("🌵 [BossController] Salva de Espinhos disparada (Hook Serralha)!");
    }

    public static void TriggerCameraShake(float duration = 0.35f, float magnitude = 0.12f)
    {
        // Usa o CameraShakeFeedback oficial (desacoplado do Movecam.cs — nunca puxa a câmera de volta!)
        if (CameraShakeFeedback.Instance != null)
        {
            CameraShakeFeedback.TriggerShake(duration, Mathf.Clamp(magnitude * 1.15f, 0.08f, 0.55f), 30f);
            return;
        }

        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            CameraShakeFeedback shake = mainCam.GetComponent<CameraShakeFeedback>() ?? mainCam.gameObject.AddComponent<CameraShakeFeedback>();
            if (shake != null)
            {
                CameraShakeFeedback.TriggerShake(duration, Mathf.Clamp(magnitude * 1.15f, 0.08f, 0.55f), 30f);
            }
        }
    }

    // =====================================================
    // STUN
    // =====================================================

    private IEnumerator StunRoutine(float duration)
    {
        stateBeforeStun = CurrentState;
        CurrentState = BossState.Stunned;

        if (showDebugLog) Debug.Log($"[BossController] ⚡ STUNNED / STAGGERED por {duration}s!");

        // Mostra aura dourada/ciano pulsante quando o núcleo está vulnerável (+50% de dano!)
        if (isVulnerableCoreExposed)
        {
            SpawnPoiseBreakAura();
        }

        // Para completamente
        if (agent != null && agent.enabled && agent.isOnNavMesh)
            agent.isStopped = true;

        // Notifica todos
        BossEvents.RaiseBossStunned(duration);

        yield return new WaitForSeconds(duration);

        // Recupera da quebra de postura / stagger (Núcleo vulnerável fecha e Poise restaura)
        ClearPoiseBreakAura();
        isVulnerableCoreExposed = false;
        currentPoise = maxPoise;

        if (CurrentState == BossState.Stunned) // Garante que não mudou durante o stun
        {
            CurrentState = stateBeforeStun;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
                agent.isStopped = false;

            if (showDebugLog) Debug.Log($"[BossController] 🔄 Stun/Stagger acabou. Postura recuperada. Voltando para {CurrentState}.");
        }

        stunCoroutine = null;
    }

    // =====================================================
    // MORTE
    // =====================================================

    public void TriggerDeathSequence()
    {
        // Se visualPhase3 existir, ativa imediatamente
        if (visualPhase3 != null)
        {
            if (visualPhase2 != null) visualPhase2.SetActive(false);
            visualPhase3.SetActive(true);

            Animator p3Anim = visualPhase3.GetComponentInChildren<Animator>(true);
            if (p3Anim != null)
            {
                animator = p3Anim;
                if (phase3AnimatorController != null)
                {
                    animator.runtimeAnimatorController = phase3AnimatorController;
                }
            }
        }
        CurrentPhase = 3;
        OnBossDeath();
    }

    private bool isDeathSequenceRunning = false;

    /// <summary>
    /// Chamado pelo DummyHealth.onDeathOverride quando o HP chega a 0.
    /// NÃO usa o Destroy padrão — controla a animação de derrota.
    /// </summary>
    private void OnBossDeath()
    {
        if (CurrentState == BossState.Dead || isDeathSequenceRunning) return;
        isDeathSequenceRunning = true;

        // REGRA ABSOLUTA: O Boss só morre definitivamente no final da FASE 3!
        if (CurrentPhase < 3)
        {
            isDeathSequenceRunning = false;
            if (CurrentPhase == 1)
            {
                TransitionToPhase(2);
            }
            else if (CurrentPhase == 2)
            {
                TransitionToPhase(3);
            }
            return;
        }

        CurrentState = BossState.Dead;
        CurrentPhase = 0;
        phase3FrenzyActivated = false;
        InterruptActiveCombatActions();
        SetPhase3VisualRenderersEnabled(true);
        ClearPhase3CoreAura();
        CleanupAllArenaAcidPuddles();
        RestoreTimeScaleIfNotPaused();
        if (deathSound != null) PlayDeathSound();
        else if (bossAudio != null) bossAudio.PlayDeathSound();

        if (showDebugLog) Debug.Log("[BossController] 💀 BOSS DERROTADO NO FINAL DA FASE 3!");

        // Para a movimentação e navegação
        if (agent != null && agent.enabled)
        {
            agent.isStopped = true;
            agent.enabled = false;
        }

        StopAllCoroutines();

        // Desativa refração/invisibilidade
        if (IsInvisible) SetRefraction(false);

        // Desativa todos os hitboxes de ataque
        DisableAllHitboxes();

        // Para imediatamente todas as partículas ativas no corpo para não ficarem flutuando no ar
        ParticleSystem[] existingParticles = GetComponentsInChildren<ParticleSystem>();
        foreach (var ps in existingParticles)
        {
            if (ps != null)
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        // Destrói o selo da arena liberando passagem
        if (arenaSeal != null)
        {
            Destroy(arenaSeal);
            if (showDebugLog) Debug.Log("[BossController] 🚪 Selo da arena destruído — caminho aberto!");
        }

        // Notifica evento de vitória para o jogo
        BossEvents.RaiseBossDefeated();

        // Dispara a animação de morte
        StartCoroutine(DeathAnimation());
    }

    /// <summary>
    /// Retorna o Transform exato do tórax / peito (Chest) da malha animada do Boss.
    /// </summary>
    private Transform GetChestTransform(Animator anim)
    {
        if (anim != null)
        {
            // 1. Tenta obter pelo Mecanim Humanoid Avatar
            Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest);
            if (chest == null) chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            if (chest == null) chest = anim.GetBoneTransform(HumanBodyBones.Spine);
            if (chest != null) return chest;

            // 2. Busca recursiva pelos nomes dos ossos na hierarquia
            string[] chestNames = new string[] { "mixamorig:Spine2", "mixamorig:Spine1", "mixamorig:Spine", "Spine2", "Spine1", "Chest", "mixamorig:Hips" };
            foreach (var name in chestNames)
            {
                Transform found = FindBoneRecursive(anim.transform, name);
                if (found != null) return found;
            }
        }

        return transform;
    }

    private Transform FindBoneRecursive(Transform parent, string boneName)
    {
        if (parent.name.Equals(boneName, System.StringComparison.OrdinalIgnoreCase)) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindBoneRecursive(parent.GetChild(i), boneName);
            if (found != null) return found;
        }
        return null;
    }

    private IEnumerator DeathAnimation()
    {
        // 1. Garante que o visual da Fase 3 está ativo e configurado
        if (visualPhase3 != null)
        {
            if (visualPhase2 != null) visualPhase2.SetActive(false);
            visualPhase3.SetActive(true);
        }

        Animator activeAnim = null;
        if (visualPhase3 != null && visualPhase3.activeInHierarchy)
            activeAnim = visualPhase3.GetComponentInChildren<Animator>(true);
        if (activeAnim == null && visualPhase2 != null && visualPhase2.activeInHierarchy)
            activeAnim = visualPhase2.GetComponentInChildren<Animator>(true);
        if (activeAnim == null)
            activeAnim = animator;

        if (activeAnim != null)
        {
            activeAnim.enabled = true;
            activeAnim.speed = 1f;

            if (phase3AnimatorController != null && visualPhase3 != null && visualPhase3.activeInHierarchy)
            {
                activeAnim.runtimeAnimatorController = phase3AnimatorController;
            }

            activeAnim.ResetTrigger("bossLowAttack");
            activeAnim.ResetTrigger("bossUpAttack");
            activeAnim.ResetTrigger("ThornVolley");
            activeAnim.ResetTrigger("AcidSpit");
            try { activeAnim.SetTrigger("Die"); } catch { }
            try { activeAnim.SetTrigger("DeathBoss"); } catch { }

            // Força a execução direta do estado "Die" ou "DeathBoss"
            if (activeAnim.HasState(0, Animator.StringToHash("Die")))
                activeAnim.Play("Die", 0, 0f);
            else if (activeAnim.HasState(0, Animator.StringToHash("DeathBoss")))
                activeAnim.Play("DeathBoss", 0, 0f);

            activeAnim.Update(0f);
        }

        // 2. Aguarda a queda do Boss até atingir o chão (~2 segundos)
        yield return new WaitForSeconds(2.0f);

        // Impacto do corpo caindo no chão: tremor de tela
        TriggerCameraShake(0.30f, 0.25f);

        // DISPARO ÚNICO DO EFEITO DE FOLHAS: Acontece no CHEST (peito) do Boss, EXATAMENTE UMA VEZ
        Transform chestBone = GetChestTransform(activeAnim);
        Vector3 chestPos = chestBone != null ? chestBone.position : (transform.position + transform.forward * 1.8f);
        VFXManager.Play(VFXType.CocoonLeavesBurst, chestPos, Quaternion.identity);

        // 3. Momento de silêncio e vitória: corpo inerte no chão por 2 segundos
        yield return new WaitForSeconds(2.0f);

        if (showDebugLog) Debug.Log("[BossController] 🌱 O Boss está sendo absorvido pela terra...");

        // 4. Inicia o afundamento / sucção para dentro do planeta (SEM disparar novos efeitos repetidos)
        Vector3 startSinkPos = transform.position;
        float sinkDepth = 3.5f;     // Metros que ele afunda para sumir sob o chão
        float sinkDuration = 3.2f;  // Tempo suave de sucção
        float elapsed = 0f;

        while (elapsed < sinkDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / sinkDuration;
            // Interpolação suave de afundamento
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            transform.position = startSinkPos + Vector3.down * (smoothT * sinkDepth);
            yield return null;
        }

        // 5. Abre a Fenda Pós-Boss na arena (em vez de travar direto na VictoryScreen) e destrói o Boss
        Vector3 preferredRiftPos = endlessRiftSpawnAnchor != null ? endlessRiftSpawnAnchor.position : startSinkPos;
        EndlessRiftPortal.SpawnAtSafeArenaPosition(preferredRiftPos, bossInitialArenaPos, endlessRiftPrefab, transform);
        bool alreadyEndless = RunManager.instance != null && RunManager.instance.isEndlessMode;
        EndlessRiftPortal.ShowRiftOpenedBanner(alreadyEndless);

        Destroy(gameObject);
    }

    // =====================================================
    // GIZMOS
    // =====================================================

#if UNITY_EDITOR
        // Atalho já existente
#endif
    // =====================================================
    // 🧪 API DO PAINEL SANDBOX (F8) — TESTE ISOLADO DE CADA ANIMAÇÃO / ATAQUE
    // =====================================================

    public string GetCurrentAnimatorStateDebugName()
    {
        if (animator == null) return "None";
        AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
        string[] known = new string[]
        {
            "BossIdle", "BossWalk", "BossSprint", "BossSwipe", "BossPunch", "BossSpin360",
            "STOMP", "JumpAttack", "SpellWide", "SpellGround", "SpellStunSimple", "PowerUp",
            "Idle", "Walk", "Attack_Low", "Attack_Uppercut", "Roar", "AcidSpit", "ThornVolley", "Die",
            "BlockRight", "BlockLeft", "Dodge", "Crouching", "Jumping", "SpellDemorado", "SpellUppercut", "BattleCry", "Taunt"
        };
        for (int i = 0; i < known.Length; i++)
        {
            if (st.IsName(known[i])) return known[i];
        }
        return $"Hash({st.shortNameHash})";
    }

    public void SandboxSetPausedAI(bool paused)
    {
        OverrideMovement = paused;
        if (paused)
        {
            StopSandboxLocomotionTest();
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        else
        {
            StopSandboxLocomotionTest();
            if (agent != null && agent.enabled && agent.isOnNavMesh && CanInitiateAction && !IsDead && !IsStunned)
            {
                agent.isStopped = false;
            }
        }
    }

    public void SandboxStopAll()
    {
        StopSandboxLocomotionTest();
        OverrideMovement = true;

        BossPhase2_Refraction activeRefraction = GetComponent<BossPhase2_Refraction>();
        if (activeRefraction != null && activeRefraction.IsRefracting)
            activeRefraction.CancelRefraction(wasBroken: false);
        isInRefractionSequence = false;

        InterruptActiveCombatActions();

        BossArmStretch stretch = GetComponent<BossArmStretch>();
        if (stretch != null) stretch.ResetAllBoneScales();

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
        if (animator != null)
        {
            animator.speed = 1.0f;
            animator.SetBool("IsWalking", false);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", 0f);
            if (animator.HasState(0, Animator.StringToHash("BossIdle"))) animator.Play("BossIdle", 0, 0f);
            else if (animator.HasState(0, Animator.StringToHash("Idle"))) animator.Play("Idle", 0, 0f);
        }
    }

    public void SandboxBringNearPlayer(float distance = 5.5f)
    {
        if (playerTransform == null) playerTransform = FindPlayerTransform();
        if (playerTransform == null) return;

        Vector3 fwd = Vector3.ProjectOnPlane(playerTransform.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 dest = playerTransform.position + fwd.normalized * distance;
        if (NavMesh.SamplePosition(dest, out NavMeshHit hit, 6.0f, NavMesh.AllAreas))
            dest = hit.position;

        if (agent != null && agent.enabled) agent.Warp(dest);
        else transform.position = dest;

        Vector3 look = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
        if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
    }

    private void StopSandboxLocomotionTest()
    {
        if (sandboxLocomotionCoroutine != null)
        {
            StopCoroutine(sandboxLocomotionCoroutine);
            sandboxLocomotionCoroutine = null;
        }
        isSandboxLocomotionTest = false;
    }

    public void SandboxStartLocomotionTest(bool sprint, bool moveBackAndForth)
    {
        SandboxStopAll();
        isSandboxLocomotionTest = true;
        sandboxLocomotionCoroutine = StartCoroutine(SandboxLocomotionRoutine(sprint, moveBackAndForth));
    }

    private IEnumerator SandboxLocomotionRoutine(bool sprint, bool moveBackAndForth)
    {
        if (animator == null) yield break;

        // Garante que Walk no lugar e Walk ida/volta rodem na EXATA mesma velocidade (5.4 m/s -> animator.speed = 1.0)!
        float targetSpeed = GetEffectiveMoveSpeed(false);
        Vector3 originPos = transform.position;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 farPos = originPos + fwd * 7.0f;
        if (NavMesh.SamplePosition(farPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
            farPos = hit.position;

        bool goingToFar = true;
        while (isSandboxLocomotionTest && !IsDead)
        {
            animator.SetBool("IsWalking", true);
            animator.SetBool("isSprinting", false);
            animator.SetFloat("Speed", targetSpeed);
            animator.speed = Mathf.Clamp(targetSpeed / 5.4f, 0.96f, 1.12f);

            if (moveBackAndForth)
            {
                Vector3 goal = goingToFar ? farPos : originPos;
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                    agent.updateRotation = true;
                    agent.speed = targetSpeed;
                    agent.stoppingDistance = 0.25f;
                    agent.SetDestination(goal);
                }
                else
                {
                    transform.position = Vector3.MoveTowards(transform.position, goal, targetSpeed * Time.deltaTime);
                    Vector3 d = Vector3.ProjectOnPlane(goal - transform.position, Vector3.up);
                    if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d.normalized);
                }

                float rem = Vector3.Distance(
                    new Vector3(transform.position.x, 0f, transform.position.z),
                    new Vector3(goal.x, 0f, goal.z));
                if (rem <= 0.65f) goingToFar = !goingToFar;
            }
            else if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }

            yield return null;
        }
    }

    public void SandboxRunAction(string actionId)
    {
        SandboxStopAll();

        if (playerTransform == null) playerTransform = FindPlayerTransform();
        if (playerTransform != null)
        {
            Vector3 look = Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up);
            if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
        }

        // Garante fase visual certa ao clicar em botão da Fase 2 ou Fase 3
        if (actionId.StartsWith("Phase2_") && CurrentPhase != 2)
        {
#if UNITY_EDITOR
            DebugSkipToPhase(2);
            SandboxStopAll();
#endif
        }
        else if (actionId.StartsWith("Phase3_") && CurrentPhase != 3)
        {
#if UNITY_EDITOR
            DebugSkipToPhase(3);
            SandboxStopAll();
#endif
        }

        switch (actionId)
        {
            case "Phase2_Swipe":
                activeActionCoroutine = StartCoroutine(PerformMeleeAttack("bossSwipe"));
                break;
            case "Phase2_Punch":
                activeActionCoroutine = StartCoroutine(PerformMeleeAttack("bossPunch"));
                break;
            case "Phase2_Combo12":
                activeActionCoroutine = StartCoroutine(Phase2ComboRoutine(forceFollowUpSpin: true));
                break;
            case "Phase2_Spin360":
                activeActionCoroutine = StartCoroutine(BossSpin360Routine());
                break;
            case "Phase2_Stomp":
                activeActionCoroutine = StartCoroutine(PerformMeleeAttack("bossStomp"));
                break;
            case "Phase2_Jump":
                activeActionCoroutine = StartCoroutine(PerformMeleeAttack("bossJumpAttack"));
                break;
            case "Phase2_Barrage":
                activeActionCoroutine = StartCoroutine(BossCrystalBarrageRoutine());
                break;
            case "Phase2_Teleport":
                activeActionCoroutine = StartCoroutine(SharpBlurTeleportRoutine());
                break;
            case "Phase2_SpikesRandom":
                PerformBossSpellWide(0);
                break;
            case "Phase2_SpikesRings":
                PerformBossSpellWide(1);
                break;
            case "Phase2_SpikesStar":
                PerformBossSpellWide(2);
                break;
            case "Phase2_SpikeLine":
                PerformBossSpikeLine();
                break;
            case "Phase2_ElasticPull":
                PerformBossElasticPull();
                break;
            case "Phase2_SkyStun":
                PerformGolemStunCast(stunRadius: 4.5f, stunDuration: 1.8f, telegraphTime: 0.80f);
                break;
            case "Phase2_MirrorHunt":
                BossPhase2_Refraction refr = GetComponent<BossPhase2_Refraction>();
                if (refr != null) refr.TriggerRefractionForSandbox();
                break;
            case "Phase2_PoiseBreak":
                TriggerPoiseBreak(3.2f);
                break;
            case "Phase3_LowSolo":
                activeActionCoroutine = StartCoroutine(Phase3LowAttackSoloRoutine());
                break;
            case "Phase3_UppercutSolo":
                activeActionCoroutine = StartCoroutine(Phase3UppercutSoloRoutine());
                break;
            case "Phase3_Combo":
                activeActionCoroutine = StartCoroutine(Phase3ElasticComboRoutine());
                break;
            case "Phase3_VineLunge":
                PerformPhase3VineLunge();
                break;
            case "Phase3_AcidSpit":
                PerformAcidSpit();
                break;
            case "Phase3_AcidBurst":
                PerformPhase3AcidBurst();
                break;
            case "Phase3_SmokeBarrage":
                PerformPhase3SmokeBarrage();
                break;
            case "Phase3_AcidBreath":
                PerformPhase3AcidBreathSweep();
                break;
            case "Phase3_BurrowAmbush":
                PerformPhase3BurrowAmbush();
                break;
            case "Phase3_EssenceBeam":
                PerformPhase3EssenceBeam();
                break;
            case "Phase3_ChasingRootsAoE":
                PerformPhase3ChasingRootsAoE();
                break;
            case "Phase3_VineCage":
                PerformPhase3VineCage();
                break;
            case "Phase3_Taunt":
                PerformPhase3Taunt();
                break;
            case "Phase3_BlockRight":
                PerformPhase3BlockForSandbox(useRightBlock: true, guardBroken: false);
                break;
            case "Phase3_BlockLeft":
                PerformPhase3BlockForSandbox(useRightBlock: false, guardBroken: false);
                break;
            case "Phase3_BlockBreak":
                PerformPhase3BlockForSandbox(useRightBlock: true, guardBroken: true);
                break;
            case "Phase3_Dodge":
                PerformPhase3DodgeForSandbox();
                break;
            case "Phase3_CleanupHazards":
                CleanupAllArenaAcidPuddles();
                if (playerTransform != null) ToxicMiasmaStatus.ClearFromPlayer(playerTransform.gameObject);
                break;
            case "Phase3_ToxicRoots":
                PerformPhase3ToxicRoots();
                break;
            case "Phase3_TriggerFrenzy":
                TriggerPhase3FrenzyNow();
                break;
        }
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        float meleeRange = phaseConfig != null ? phaseConfig.baseMeleeRange : 4f;

        // Range de melee
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, meleeRange);

        // Hitbox de melee
        Gizmos.color = new Color(1f, 0f, 0f, 0.2f);
        Gizmos.DrawSphere(transform.position + transform.forward * 2f, meleeRange * 0.6f);

        // Indicador de fase (cor muda por fase)
        switch (CurrentPhase)
        {
            case 1: Gizmos.color = Color.cyan; break;
            case 2: Gizmos.color = Color.magenta; break;
            case 3: Gizmos.color = Color.green; break;
            default: Gizmos.color = Color.gray; break;
        }
        Gizmos.DrawWireCube(transform.position + Vector3.up * 3f, Vector3.one * 0.5f);
    }
#endif
}
