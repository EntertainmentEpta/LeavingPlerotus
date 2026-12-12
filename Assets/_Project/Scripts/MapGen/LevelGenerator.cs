using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Gerador de nível procedural baseado em ConnectionPoints.
///
/// COMO FUNCIONA:
///   1. Instancia a Safe Room na origem.
///   2. Coleta todos os ConnectionPoints do tipo "Saida" da sala inicial.
///   3. Para cada saída livre, tenta parear com a "Entrada" de um novo prefab compatível.
///   4. Usa AlignRooms para encaixar os dois transforms perfeitamente.
///   5. Repete até atingir maxMainRooms ou esgotar as saídas.
///   6. Saídas restantes viram: ExitRoom, MerchantRoom ou DeadEnd.
///
/// SETUP NO INSPECTOR:
///   • startRoomPrefab    → Sala inicial (Safe Room) com ConnectionPoints configurados.
///   • mainRoomPrefabs    → Lista de salas de combate, orgânicas, Y-shape, etc.
///   • transitionRoomPrefab → Corredor de transição com 1 Entrada + 1 Saida.
///   • merchantRoomPrefab, merchantPrefab, exitRoomPrefab, deadEndPrefab → especiais.
///
/// REGRA DE SETUP DOS PREFABS:
///   Cada prefab DEVE ter exatamente 1 ConnectionPoint(Entrada) e N ConnectionPoints(Saida).
///   O forward de cada ConnectionPoint deve apontar para FORA da sala.
/// </summary>
public class LevelGenerator : MonoBehaviour
{
    public static LevelGenerator Instance { get; private set; }
    private GameObject startRoomInstance;

    void Awake()
    {
        Instance = this;
        EnsureAudioListenerInGameScene();
        if (GetComponent<AbyssBackdropController>() == null)
        {
            gameObject.AddComponent<AbyssBackdropController>();
        }
        if (barrierPrefab == null)
        {
            barrierPrefab = Resources.Load<GameObject>("Barreira");
#if UNITY_EDITOR
            if (barrierPrefab == null)
                barrierPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enviroment/Map/New map/BossRoom/Barreira.prefab");
#endif
        }
#if UNITY_EDITOR
        if (antiVoidTilePrefab == null)
        {
            antiVoidTilePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Enviroment/Map/KitModular_6x6/FBX/Tile_00_Paredao_Cheio.fbx");
        }
#endif
    }

    void Start()
    {
        // Se a GameScene for iniciada diretamente no Editor da Unity (sem passar pelo Menu/GameManager)
        if (GameManager.instance == null)
        {
            EnsureAudioListenerInGameScene();
            GameManager.EnsureInstance().GenerateCurrentSceneWithLoading(this);
        }
    }

    private void EnsureAudioListenerInGameScene()
    {
        AudioListener.volume = 1f;
        AudioListener.pause = false;

        if (Object.FindFirstObjectByType<AudioListener>() == null)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.gameObject.AddComponent<AudioListener>();
            }
            else
            {
                GameObject listenerObj = new GameObject("GameScene_AudioListener");
                listenerObj.AddComponent<AudioListener>();
                listenerObj.transform.position = new Vector3(0, 10, 0);
            }
            Debug.Log("[GameScene Audio Bootstrap] AudioListener inicializado para garantir sons na GameScene.");
        }
    }

    // =========================================================
    // INSPECTOR
    // =========================================================

    [Header("Prefabs das Salas")]
    [Tooltip("A sala inicial (Safe Room). Deve ter 1 Entrada (usada como âncora) e N Saídas.")]
    public GameObject startRoomPrefab;

    [Tooltip("Pool de salas de combate, orgânicas, Y-shape, etc. Misture quantas quiser.")]
    public List<GameObject> mainRoomPrefabs;

    [Tooltip("Pool de corredores de ligação entre salas. Devem ter 1 Entrada e 1 Saída.")]
    public List<GameObject> transitionRoomPrefabs = new List<GameObject>();

    [Header("Prefabs Especiais")]
    public GameObject merchantRoomPrefab;
    public GameObject merchantPrefab;

    [Tooltip("Sala final com portal para o próximo nível. Deve ter 1 Entrada.")]
    public GameObject exitRoomPrefab;

    [Tooltip("Lista de prefabs de becos sem saída (raízes, tocos, rochas). Sorteia aleatoriamente entre eles para variar a dungeon.")]
    public List<GameObject> deadEndPrefabs = new List<GameObject>();

    [Tooltip("Prefab legado único (usado como fallback se a lista acima estiver vazia). Deve ter 1 Entrada.")]
    public GameObject deadEndPrefab;

    public GameObject GetRandomDeadEndPrefab()
    {
        if (deadEndPrefabs != null && deadEndPrefabs.Count > 0)
        {
            var valid = deadEndPrefabs.Where(p => p != null).ToList();
            if (valid.Count > 0) return valid[mapRng.Next(0, valid.Count)];
        }
        return deadEndPrefab;
    }

    [Header("Anomalia / Fissura de Lore")]
    [Tooltip("Prefab da sala de Anomalia (Necrose do Fungo). Se nulo, converte um DeadEnd dinamicamente.")]
    public GameObject anomalyRoomPrefab;

    [Range(0f, 1f)]
    [Tooltip("Chance de cada beco sem saída restante gerar a Sala de Anomalia (máx 1 por run).")]
    public float anomalyRoomChance = 0.46f;

    [Header("Boss Fight")]
    [Tooltip("Prefab da sala de Boss Fight (Round 4). Deve ter 1 ConnectionPoint(Entrada).\nQuando o round boss for detectado, apenas Safe Room + Boss Room são gerados.")]
    public GameObject bossRoomPrefab;

    [Header("Barreiras de Combate")]
    [Tooltip("Prefab do modelo 3D da barreira (ex: Barreira.prefab). Se atribuído, é repassado automaticamente para todas as salas.")]
    public GameObject barrierPrefab;

    [Tooltip("Ajuste vertical de altura (eixo Y) da barreira na porta.")]
    public float barrierYOffset = 1.0f;

    [Header("Regras de Geração")]
    [Tooltip("Número alvo de salas principais (sem contar especiais).")]
    public int maxMainRooms = 10;

    [Tooltip("Quantas vezes o mesmo prefab pode aparecer por run. Evita repetição excessiva.")]
    public int roomLimitPerType = 5;

    [Header("Chances Progressivas do Mercador por Fase")]
    [Tooltip("Chance do Mercador aparecer na Fase 1 (10%).")]
    [Range(0f, 1f)] public float merchantChancePhase1 = 0.10f;

    [Tooltip("Chance do Mercador aparecer na Fase 2 (20%).")]
    [Range(0f, 1f)] public float merchantChancePhase2 = 0.20f;

    [Tooltip("Chance do Mercador aparecer na Fase 3 (30%).")]
    [Range(0f, 1f)] public float merchantChancePhase3 = 0.30f;

    [Header("Lore e Escrituras")]
    [Tooltip("Chance balanceada de uma página de escritura ancestral aparecer na dungeon nesta fase (+30% aumentada).")]
    [Range(0f, 1f)] public float scriptureSpawnChance = 0.60f;

    [Header("Configurações")]
    [Tooltip("Delay extra após a geração antes de notificar o GameManager (para assets carregarem).")]
    public float extraLoadDelay = 1.0f;

    [Header("Alinhamento")]
    [Tooltip("Posição Y do chão de todas as salas. Ajuste se as salas flutuarem ou afundarem.")]
    public float roomFloorY = 0f;

    [Header("Anti-Sobreposição")]
    [Tooltip("Margem (metros) aplicada ao bounds check. Aumente se salas legítimas forem descartadas (falso positivo). Diminua se ainda houver colisões.")]
    public float overlapTolerance = 0.5f;

    [Header("Dither Fade nas Paredes Altas da Dungeon (Opcional)")]
    [Tooltip("Desativado por padrão: na dungeon o Spring Arm vertical da câmera (MoveCam) sobe sobre paredes altas para esconder malhas ocas sem transparência.")]
    public bool applyDitherWallFadeToDungeonRooms = false;
    [Tooltip("Referência direta ao shader Custom/DitherWall_URP (garante inclusão em Builds).")]
    public Shader dungeonDitherWallShader;
    [Tooltip("Distância mínima da câmera onde a parede fica invisível.")]
    public float dungeonDitherNearDistance = 1.5f;
    [Tooltip("Distância da câmera onde a parede volta a ficar sólida.")]
    public float dungeonDitherFarDistance = 5.8f;
    [Tooltip("Raio do recorte pontilhado ao redor do player quando uma parede alta fica na frente da câmera.")]
    public float dungeonDitherPlayerRadius = 3.2f;
    [Tooltip("Suavidade da borda do recorte ao redor do player.")]
    public float dungeonDitherPlayerFeather = 1.4f;
    [Tooltip("Offset Y do recorte (1.6 = corta apenas paredes acima da cintura, nunca o chão).")]
    public float dungeonDitherPlayerYOffset = 1.6f;
    [Range(1f, 6f)]
    public float dungeonDitherDotSize = 3.0f;

    [Header("Kit Modular 6x6 — Mundo Contínuo & Anti-Void Global")]
    [Tooltip("Quando ativado, preenche automaticamente todas as células vazias ao redor do andar inteiro com Tile_00_Paredao_Cheio (zero sobreposição entre salas e zero void).")]
    public bool useGlobalAntiVoid6x6 = false;
    [Tooltip("Prefab/FBX do bloco fechado 6x6 usado no preenchimento anti-void global (Tile_00_Paredao_Cheio).")]
    public GameObject antiVoidTilePrefab;
    [Tooltip("Tamanho em metros de cada célula do grid modular (padrão 6m).")]
    public float antiVoidTileSize = 6.0f;
    [Tooltip("Quantos anéis de Tile_00_Paredao_Cheio cercam todo o andar (3 anéis = 18 metros anti-void).")]
    [Range(1, 5)] public int antiVoidRings = 3;
    [Tooltip("Prioriza expandir o mapa continuamente para a Direita (+X) e Cima/Frente (+Z), evitando que o mapa fique voltando pra trás.")]
    public bool preferForwardRightFlow = false;
    [Tooltip("Quando Fluxo Direcional está ativo, evita expandir para a Esquerda (-X) sempre que houver outra saída disponível.")]
    public bool blockWestwardBacktrack = true;

    private GameObject globalAntiVoidContainer;

    // =========================================================
    // ESTADO INTERNO
    // =========================================================

    /// <summary>Contagem de usos de cada prefab (por nome) na run atual.</summary>
    private Dictionary<string, int> roomCounts = new Dictionary<string, int>();

    /// <summary>Fila de ConnectionPoints do tipo Saida ainda não conectados.</summary>
    private List<ConnectionPoint> openOutputs = new List<ConnectionPoint>();

    private Transform playerSpawnPoint;
    public Transform PlayerSpawnPoint => playerSpawnPoint;
    private bool merchantRoomSpawned = false;
    private bool exitRoomSpawned = false;
    private bool anomalyRoomSpawned = false;
    private int roomSequenceCounter = 0;
    // Sorteador exclusivo do mapa. É recriado a cada GenerateLevel() a partir da seed da run.
    private System.Random mapRng = new System.Random();
    private NavMeshDataInstance activeNavMeshInstance;
    private NavMeshData activeNavData;
    private readonly Dictionary<Material, Material> runtimeDitherMaterialCache = new Dictionary<Material, Material>();

    /// <summary>Bounds de todas as salas já confirmadas no mapa — (referência + bounds) para exclusão de vizinhos diretos.</summary>
    private List<(GameObject room, Bounds bounds)> placedRoomBounds = new List<(GameObject, Bounds)>();

    private int currentGenerationAttempt = 0;
    private const int MaxGenerationAttempts = 6;

    // =========================================================
    // API PÚBLICA
    // =========================================================

    /// <summary>Chamado pelo GameManager para iniciar a geração.</summary>
    public void GenerateLevel()
    {
        currentGenerationAttempt = 0;
        // Cria o sorteador do mapa a partir da seed (mesma seed + mesmo round = mesmo mapa).
        mapRng = RunManager.instance != null
            ? RunManager.instance.CreateMapRng()
            : new System.Random();
        GenerateLevelInternal();
    }

    private void CleanupGeneratedGeometry()
    {
        // Destroi todas as salas/transições/becos registrados em placedRoomBounds
        for (int i = 0; i < placedRoomBounds.Count; i++)
        {
            if (placedRoomBounds[i].room != null)
            {
                Destroy(placedRoomBounds[i].room);
            }
        }

        if (startRoomInstance != null)
        {
            Destroy(startRoomInstance);
            startRoomInstance = null;
        }

        if (globalAntiVoidContainer != null)
        {
            Destroy(globalAntiVoidContainer);
            globalAntiVoidContainer = null;
        }

        // Destroi salas antigas da geração anterior se existirem na cena
        RoomController[] oldRooms = Object.FindObjectsByType<RoomController>(FindObjectsSortMode.None);
        foreach (var r in oldRooms)
        {
            if (r != null && r.gameObject != null)
            {
                Destroy(r.transform.root != null ? r.transform.root.gameObject : r.gameObject);
            }
        }

        NextLevelTrigger[] oldExits = Object.FindObjectsByType<NextLevelTrigger>(FindObjectsSortMode.None);
        foreach (var ex in oldExits)
        {
            if (ex != null && ex.transform.root != null)
            {
                Destroy(ex.transform.root.gameObject);
            }
        }

        RoomBarrier[] lingering = FindObjectsByType<RoomBarrier>(FindObjectsSortMode.None);
        foreach (var lb in lingering)
        {
            if (lb != null) Destroy(lb.gameObject);
        }

        roomCounts.Clear();
        openOutputs.Clear();
        placedRoomBounds.Clear();
        CleanupRuntimeDitherMaterials();
        merchantRoomSpawned = false;
        exitRoomSpawned = false;
        anomalyRoomSpawned = false;
        roomSequenceCounter = 0;
    }

    private IEnumerator RetryGenerationNextFrame(string reason)
    {
        currentGenerationAttempt++;
        Debug.LogWarning($"[LevelGenerator] 🔄 {reason} — Refazendo geração do andar (tentativa {currentGenerationAttempt}/{MaxGenerationAttempts})...");
        CleanupGeneratedGeometry();
        // Aguarda 1 frame para a Unity concluir Destroy() e remover todos os colliders/ConnectionPoints antigos
        yield return null;
        GenerateLevelInternal();
    }

    private void GenerateLevelInternal()
    {
        CleanupGeneratedGeometry();

        // --- Progressão de Rounds: ajusta maxMainRooms dinamicamente ---
        bool isBossRound = false;
        if (RunManager.instance != null)
        {
            isBossRound = RunManager.instance.isBossRound;
            if (!isBossRound)
            {
                maxMainRooms = RunManager.instance.GetMaxRoomsForCurrentLevel();
                if (RunManager.instance.isEndlessMode)
                    Debug.Log($"[LevelGenerator] ♾️ Endless Nível {RunManager.instance.currentLevel} (Andar {RunManager.instance.endlessFloorCount}) — gerando {maxMainRooms} salas principais.");
                else
                    Debug.Log($"[LevelGenerator] 🗺️ Round {RunManager.instance.currentLevel}/{RunManager.instance.totalLevels} — gerando {maxMainRooms} salas principais.");
            }
            else
            {
                if (RunManager.instance.isEndlessMode)
                    Debug.Log($"[LevelGenerator] 🏆 Endless Nível {RunManager.instance.currentLevel} (Andar {RunManager.instance.endlessFloorCount}) — BOSS DO CICLO!");
                else
                    Debug.Log($"[LevelGenerator] 🏆 Round {RunManager.instance.currentLevel}/{RunManager.instance.totalLevels} — BOSS FIGHT!");
            }
        }

        // --- Instancia a Safe Room na origem ---
        // Usa a rotação salva no prefab (não força identity) para respeitar correções de eixo do FBX
        GameObject startRoom = Instantiate(startRoomPrefab, Vector3.zero, startRoomPrefab.transform.rotation);
        startRoomInstance = startRoom;

        playerSpawnPoint = FindNamedChild(startRoom.transform, "Player_StartPoint");
        if (playerSpawnPoint == null)
        {
            Debug.LogError("[LevelGenerator] Safe Room não tem um filho chamado 'Player_StartPoint'!");
            return;
        }

        // Registra bounds da Safe Room como âncora para o sistema anti-sobreposição
        RegisterRoomBounds(startRoom);

        // Sanitiza a Safe Room inicial (remove colisores de portas residuais e configura RoomController)
        SanitizeStartRoom(startRoom);

        // Registra as saídas da Safe Room (pula a Entrada, que fica no West/Nave)
        RegisterOutputPoints(startRoom, isStartRoom: true);

        // Spawna o Caderno do Pesquisador se ainda não foi recuperado pelo jogador
        TrySpawnResearcherBookInStartRoom(startRoom);

        if (isBossRound)
            StartCoroutine(BossGenerationCoroutine());
        else
            StartCoroutine(GenerationLoop(roomCount: 1));
    }

    // =========================================================
    // BOSS GENERATION
    // =========================================================

    /// <summary>
    /// Corrotina usada no round de Boss Fight.
    /// Pula a geração procedural normal e conecta o bossRoomPrefab
    /// diretamente à primeira saída disponível da Safe Room.
    /// </summary>
    IEnumerator BossGenerationCoroutine()
    {
        if (bossRoomPrefab == null)
        {
            Debug.LogError("[LevelGenerator] ❌ bossRoomPrefab não definido no Inspector! " +
                           "Arraste o prefab de Boss Fight no campo 'Boss Room Prefab' do LevelGenerator.");
            yield break;
        }

        if (openOutputs.Count == 0)
        {
            Debug.LogError("[LevelGenerator] ❌ Safe Room não tem saídas disponíveis para conectar o Boss!");
            yield break;
        }

        // Pega a primeira saída da Safe Room
        ConnectionPoint bossOutput = openOutputs[0];
        openOutputs.RemoveAt(0);
        bossOutput.isOccupied = true;

        GameObject bossRoom = Instantiate(bossRoomPrefab);
        ConnectionPoint bossEntrada = GetInputPoint(bossRoom, bossOutput.connectionTag, bossOutput.transform);

        if (bossEntrada != null)
        {
            AlignRooms(bossOutput.transform, bossEntrada.transform);
            bossEntrada.isOccupied = true;
            Debug.Log("[LevelGenerator] ✅ Sala de Boss conectada à Safe Room!");
        }
        else
        {
            // Fallback: posiciona na frente da saída sem alinhar sockets
            bossRoom.transform.position = bossOutput.transform.position + bossOutput.transform.forward * 20f;
            Debug.LogWarning("[LevelGenerator] ⚠️ Boss Room não tem ConnectionPoint(Entrada) compatível. Usando posição fallback.");
        }

        Debug.Log("[LevelGenerator] 🏆 BOSS FIGHT gerado!");
        yield return new WaitForSeconds(extraLoadDelay);

        TriggerItemSpawning();
        TrySpawnScripturePageInDungeon();

        EnsureSafeRoomExitUnobstructed();
        if (useGlobalAntiVoid6x6) GenerateGlobalAntiVoid6x6();
        BakeGlobalNavMesh();

        if (GameManager.instance != null)
            GameManager.instance.OnLevelReady(playerSpawnPoint);
    }

    // =========================================================
    // LOOP DE GERAÇÃO
    // =========================================================

    public int GetTargetCombatRoomCount()
    {
        if (RunManager.instance != null)
        {
            if (RunManager.instance.isBossRound)
            {
                return 0;
            }

            if (RunManager.instance.isEndlessMode)
            {
                return RunManager.instance.GetMaxRoomsForCurrentLevel();
            }

            if (RunManager.instance.roomsPerLevel != null)
            {
                int lvl = RunManager.instance.currentLevel;
                if (lvl >= 1 && lvl <= RunManager.instance.roomsPerLevel.Length)
                {
                    return RunManager.instance.roomsPerLevel[lvl - 1];
                }
            }
        }
        return maxMainRooms;
    }

    IEnumerator GenerationLoop(int roomCount)
    {
        List<ConnectionPoint> unplaceableOutputs = new List<ConnectionPoint>();
        int targetCombatRooms = GetTargetCombatRoomCount();
        Debug.Log($"[LevelGenerator] 🗺️ Iniciando geração: Meta de Salas de Combate = {targetCombatRooms} (Round {RunManager.instance?.currentLevel ?? 1}).");

        while (roomCount < targetCombatRooms && openOutputs.Count > 0)
        {
            // Pega a próxima saída (direcional +X/+Z quando preferForwardRightFlow estiver ativo, ou aleatória padrão)
            ConnectionPoint currentOutput = PickNextOpenOutput();
            if (currentOutput == null) break;

            if (currentOutput.isOccupied) continue;
            currentOutput.isOccupied = true;

            // --- Corredor de Transição (retry com todas as opções embaralhadas) ---
            if (transitionRoomPrefabs == null || transitionRoomPrefabs.Count == 0)
            {
                Debug.LogError("[LevelGenerator] transitionRoomPrefabs vazio no Inspector!");
                continue;
            }

            GameObject sourceRoom = currentOutput.transform.root.gameObject;
            List<GameObject> shuffledTransitions = ShuffledCopy(transitionRoomPrefabs);
            bool outputPlaced = false;

            foreach (GameObject selectedTransitionPrefab in shuffledTransitions)
            {
                if (selectedTransitionPrefab == null) continue;

                GameObject transitionRoom = Instantiate(selectedTransitionPrefab);
                SanitizeTransitionRoom(transitionRoom);
                ConnectionPoint[] transCPs = transitionRoom.GetComponentsInChildren<ConnectionPoint>();

                ConnectionPoint transEntrada = null;
                ConnectionPoint transSaida   = null;
                List<ConnectionPoint> availableSaidas = new List<ConnectionPoint>();

                foreach (var cp in transCPs)
                {
                    if (transEntrada == null && cp.pointType == ConnectionPoint.PointType.Entrada && !cp.isOccupied)
                        transEntrada = cp;
                    if (cp.pointType == ConnectionPoint.PointType.Saida && !cp.isOccupied)
                        availableSaidas.Add(cp);
                }

                if (availableSaidas.Count > 0)
                {
                    // Se houver múltiplas saídas (como na sala 3ways / Tree Ways), sorteia uma aleatoriamente para o avanço principal
                    transSaida = availableSaidas[mapRng.Next(0, availableSaidas.Count)];
                }

                if (transEntrada == null || transSaida == null)
                {
                    Debug.LogWarning($"[LevelGenerator] ⚠️ '{selectedTransitionPrefab.name}' sem Entrada/Saida válida. Pulando.");
                    Destroy(transitionRoom);
                    continue;
                }

                transSaida.connectionTag = currentOutput.connectionTag;
                AlignRooms(currentOutput.transform, transEntrada.transform);

                // Checa sobreposição da transição ANTES de tentar a sala principal
                if (HasOverlapWithExistingRooms(transitionRoom, excludeRoom: sourceRoom))
                {
                    Debug.LogWarning($"[LevelGenerator] ⚠️ Transição '{selectedTransitionPrefab.name}' sobrepõe. Tentando próxima...");
                    Destroy(transitionRoom);
                    continue;
                }

                // --- Sala Principal ---
                GameObject roomPrefab = GetCompatibleRoomPrefab(transSaida.connectionTag);

                if (roomPrefab == null)
                {
                    // Sem sala compatível — mantém transição e registra saída como beco
                    transEntrada.isOccupied = true;
                    RegisterRoomBounds(transitionRoom);
                    openOutputs.Add(transSaida);
                    outputPlaced = true;
                    Debug.LogWarning($"[LevelGenerator] ⚠️ Nenhum mainRoom compatível com tag='{transSaida.connectionTag}'. Transição virou beco.");
                    break;
                }

                GameObject newRoom = Instantiate(roomPrefab);
                ConnectionPoint roomEntrada = GetInputPoint(newRoom, transSaida.connectionTag, transSaida.transform);

                if (roomEntrada == null)
                {
                    Debug.LogError($"[LevelGenerator] ❌ '{roomPrefab.name}' sem Entrada compatível. Descartando.");
                    Destroy(newRoom);
                    Destroy(transitionRoom);
                    continue;
                }

                AlignRooms(transSaida.transform, roomEntrada.transform);

                if (HasOverlapWithExistingRooms(newRoom, excludeRoom: transitionRoom, secondExcludeRoom: (sourceRoom == startRoomInstance ? startRoomInstance : null)))
                {
                    Debug.LogWarning($"[LevelGenerator] ⚠️ Sala '{roomPrefab.name}' sobrepõe. Tentando próxima transição...");
                    Destroy(newRoom);
                    Destroy(transitionRoom);
                    continue;
                }

                // ✅ Par transição + sala aceito sem sobreposição
                transEntrada.isOccupied = true;
                transSaida.isOccupied = true;
                roomEntrada.isOccupied = true;

                RegisterRoomBounds(transitionRoom);
                RegisterRoomBounds(newRoom);

                roomCount++;
                roomSequenceCounter++;
                string prefabName = roomPrefab.name;
                if (!roomCounts.ContainsKey(prefabName)) roomCounts[prefabName] = 0;
                roomCounts[prefabName]++;

                RoomController roomCtrl = newRoom.GetComponentInChildren<RoomController>();
                if (roomCtrl != null)
                {
                    if (barrierPrefab != null) roomCtrl.barrierPrefab = barrierPrefab;
                    roomCtrl.barrierYOffset = barrierYOffset;
                    roomCtrl.Initialize(roomSequenceCounter);
                    roomCtrl.EnsureRuntimeDoorBarriers();
                }

                RegisterOutputPoints(newRoom, isStartRoom: false);

                // Se a transição possui saídas adicionais (ex: bifurcação Tree Ways / 3ways),
                // registra TODAS as outras saídas livres na fila openOutputs para que o gerador crie caminhos também nelas!
                foreach (var extraSaida in availableSaidas)
                {
                    if (extraSaida != null && extraSaida != transSaida && !extraSaida.isOccupied)
                    {
                        extraSaida.connectionTag = currentOutput.connectionTag;
                        openOutputs.Add(extraSaida);
                        Debug.Log($"[LevelGenerator] 🌿 Saída bifurcada adicional de '{transitionRoom.name}' ({extraSaida.gameObject.name}) adicionada à fila de expansão!");
                    }
                }

                Debug.Log($"[LevelGenerator] ✅ Sala '{prefabName}' adicionada (#{roomCount}). Saídas abertas: {openOutputs.Count}");
                outputPlaced = true;
                break;
            }



            if (!outputPlaced)
            {
                // Libera a saída e preserva para ser selada por um Beco sem saída (DeadEnd)
                currentOutput.isOccupied = false;
                unplaceableOutputs.Add(currentOutput);
                Debug.LogWarning($"[LevelGenerator] ⚠️ Saída '{currentOutput.gameObject.name}' não pôde expandir caminho principal. Preservada para ser selada por DeadEnd.");
            }

            yield return null;
        }

        // Se o gerador caiu num beco sem saída prematuro (ex.: só SafeRoom + 1 sala travada por sobreposição),
        // descarta o layout quebrado e gera o andar novamente de forma limpa!
        int minAcceptableRooms = Mathf.Min(targetCombatRooms, Mathf.Max(3, Mathf.CeilToInt(targetCombatRooms * 0.6f)));
        if (roomCount < minAcceptableRooms && currentGenerationAttempt < MaxGenerationAttempts)
        {
            StartCoroutine(RetryGenerationNextFrame($"Layout prematuro com apenas {roomCount}/{targetCombatRooms} salas"));
            yield break;
        }

        // Devolve todas as saídas não expandidas para a lista para serem obrigatoriamente fechadas
        if (unplaceableOutputs.Count > 0)
        {
            openOutputs.AddRange(unplaceableOutputs);
        }

        Debug.Log($"[LevelGenerator] Caminho principal concluído ({roomCount} salas). Processando {openOutputs.Count} saídas restantes...");
        yield return StartCoroutine(ProcessRemainingOutputs());
    }

    // =========================================================
    // PROCESSAMENTO DE SAÍDAS RESTANTES
    // =========================================================

    IEnumerator ProcessRemainingOutputs()
    {
        // 1. Escolhe a saída MAIS DISTANTE das salas geradas (não-SafeRoom) para ser a ExitRoom
        if (openOutputs.Count > 0 && !exitRoomSpawned)
        {
            List<ConnectionPoint> mainOutputs = openOutputs.Where(op => {
                if (op == null || op.isOccupied || op.transform.root == null) return false;
                string rootName = op.transform.root.gameObject.name;
                if (startRoomPrefab != null && rootName.Contains(startRoomPrefab.name)) return false;
                if (rootName.Contains("Safe")) return false;
                return true;
            }).OrderByDescending(op => Vector3.Distance(Vector3.zero, op.transform.position)).ToList();

            // Tenta primeiro com transição
            for (int i = 0; i < mainOutputs.Count; i++)
            {
                if (TrySpawnSpecialRoom(exitRoomPrefab, mainOutputs[i], "Sala de Saída", useTransition: true))
                {
                    openOutputs.Remove(mainOutputs[i]);
                    exitRoomSpawned = true;
                    break;
                }
            }

            // Se falhar com transição, tenta conexão direta sem transição nas mesmas saídas principais
            if (!exitRoomSpawned)
            {
                for (int i = 0; i < mainOutputs.Count; i++)
                {
                    if (TrySpawnSpecialRoom(exitRoomPrefab, mainOutputs[i], "Sala de Saída (direta)", useTransition: false))
                    {
                        openOutputs.Remove(mainOutputs[i]);
                        exitRoomSpawned = true;
                        break;
                    }
                }
            }
        }

        // Fallback de fase 2 em saídas livres (excluindo estritamente a SafeRoom)
        if (openOutputs.Count > 0 && !exitRoomSpawned)
        {
            List<ConnectionPoint> sortedOutputs = openOutputs.Where(op => {
                if (op == null || op.isOccupied || op.transform.root == null) return false;
                string rootName = op.transform.root.gameObject.name;
                if (startRoomPrefab != null && rootName.Contains(startRoomPrefab.name)) return false;
                if (rootName.Contains("Safe")) return false;
                return true;
            }).OrderByDescending(op => Vector3.Distance(Vector3.zero, op.transform.position)).ToList();

            for (int i = 0; i < sortedOutputs.Count; i++)
            {
                if (TrySpawnSpecialRoom(exitRoomPrefab, sortedOutputs[i], "Sala de Saída (fallback)", useTransition: false))
                {
                    openOutputs.Remove(sortedOutputs[i]);
                    exitRoomSpawned = true;
                    break;
                }
            }
        }

        // 2. Demais saídas → Mercador, Anomalia ou DeadEnd
        List<ConnectionPoint> deadEnds = new List<ConnectionPoint>(openOutputs);
        openOutputs.Clear();

        // Varre a cena para coletar qualquer ponto de saída (Saida) que tenha ficado desocupado
        // (por exemplo em salas 3-Way, 4-Way ou ramificações não expandidas).
        // A Safe Room / Start Room é EXCLUÍDA: suas outras saídas não devem receber becos.
        ConnectionPoint[] allSceneCPs = SortByPosition(FindObjectsByType<ConnectionPoint>(FindObjectsSortMode.None));
        foreach (var cp in allSceneCPs)
        {
            if (cp != null && cp.pointType == ConnectionPoint.PointType.Saida && !cp.isOccupied)
            {
                string rootName = cp.transform.root != null ? cp.transform.root.gameObject.name : "";
                if (rootName.Contains("Safe") || (startRoomPrefab != null && rootName.Contains(startRoomPrefab.name))) continue;

                if (!deadEnds.Contains(cp))
                {
                    deadEnds.Add(cp);
                }
            }
        }

        bool canSpawnMerchantInRun = (RunManager.instance == null || (!RunManager.instance.hasSpawnedMerchantThisRun && !RunManager.instance.hasCompletedPactThisRun));
        PlayerHealth pHealthCheck = Object.FindFirstObjectByType<PlayerHealth>();
        if (pHealthCheck != null && pHealthCheck.hasPactCorrupted) canSpawnMerchantInRun = false;
        if (MerchantUIController.HasInstance && MerchantUIController.Instance.HasMadePactInRun) canSpawnMerchantInRun = false;

        // Chance progressiva por fase (Fase 1: 10%, Fase 2: 20%, Fase 3: 30%, Fase 4 Boss: 0%)
        float currentMerchantChance = GetMerchantChanceForCurrentPhase();
        bool rollMerchantSpawn = canSpawnMerchantInRun && !merchantRoomSpawned && (mapRng.NextDouble() < currentMerchantChance);
        Debug.Log($"[LevelGenerator] 🧙 Sorteio do Mercador: Round={RunManager.instance?.currentLevel ?? 1}, Chance={currentMerchantChance:P0}, Sorteado={rollMerchantSpawn}");

        for (int i = 0; i < deadEnds.Count; i++)
        {
            if (deadEnds[i] == null || deadEnds[i].isOccupied) continue;

            if (rollMerchantSpawn && !merchantRoomSpawned)
            {
                if (TrySpawnMerchantRoom(deadEnds[i]))
                {
                    merchantRoomSpawned = true;
                    canSpawnMerchantInRun = false;
                    continue;
                }
            }

            TrySpawnDeadEndOrAnomaly(deadEnds[i]);
        }

        // 3. Garantia Absoluta: se ExitRoom ainda não foi conectada, força conexão à saída mais distante disponível
        if (!exitRoomSpawned && exitRoomPrefab != null)
        {
            Debug.LogWarning("[LevelGenerator] ⚠️ Buscando qualquer porta livre para conectar a ExitRoom...");

            ConnectionPoint[] allCPs = FindObjectsByType<ConnectionPoint>(FindObjectsSortMode.None);
            var sortedCPs = allCPs.Where(cp => cp != null && cp.pointType == ConnectionPoint.PointType.Saida && !cp.isOccupied)
                                  .OrderByDescending(cp => Vector3.Distance(Vector3.zero, cp.transform.position));

            foreach (var cp in sortedCPs)
            {
                if (startRoomPrefab != null && cp.transform.root.gameObject.name.Contains(startRoomPrefab.name)) continue;
                if (cp.transform.root.gameObject.name.Contains("Safe")) continue;

                if (TrySpawnSpecialRoom(exitRoomPrefab, cp, "Sala de Saída (recuperação)", useTransition: false))
                {
                    exitRoomSpawned = true;
                    Debug.Log("[LevelGenerator] ✅ ExitRoom conectada com sucesso na saída de recuperação!");
                    break;
                }
            }

            // Se não foi possível encaixar a ExitRoom sem sobreposição, refaz o andar inteiro antes de recorrer ao acoplamento forçado
            if (!exitRoomSpawned && currentGenerationAttempt < MaxGenerationAttempts)
            {
                StartCoroutine(RetryGenerationNextFrame("Não foi possível posicionar a ExitRoom sem sobreposição"));
                yield break;
            }

            // Se mesmo assim não conseguiu por causa de verificação de sobreposição estrita, força acoplamento direto no conector da porta
            if (!exitRoomSpawned)
            {
                ConnectionPoint bestCP = sortedCPs.FirstOrDefault(cp =>
                    cp != null &&
                    cp.transform.root != null &&
                    !cp.transform.root.gameObject.name.Contains("Safe") &&
                    (startRoomPrefab == null || !cp.transform.root.gameObject.name.Contains(startRoomPrefab.name)));
                if (bestCP == null)
                {
                    bestCP = FindObjectsByType<ConnectionPoint>(FindObjectsSortMode.None)
                        .Where(cp => cp != null &&
                                     cp.pointType == ConnectionPoint.PointType.Saida &&
                                     cp.transform.root != null &&
                                     !cp.transform.root.gameObject.name.Contains("Safe") &&
                                     (startRoomPrefab == null || !cp.transform.root.gameObject.name.Contains(startRoomPrefab.name)))
                        .OrderByDescending(cp => Vector3.Distance(Vector3.zero, cp.transform.position))
                        .FirstOrDefault();
                }

                if (bestCP != null)
                {
                    Debug.LogWarning($"[LevelGenerator] 🚨 Conectando ExitRoom diretamente à porta '{bestCP.gameObject.name}'!");
                    GameObject forcedExit = Instantiate(exitRoomPrefab);
                    ConnectionPoint entradaExit = GetInputPoint(forcedExit, bestCP.connectionTag, bestCP.transform);
                    if (entradaExit != null)
                    {
                        AlignRooms(bestCP.transform, entradaExit.transform);
                        bestCP.isOccupied = true;
                        entradaExit.isOccupied = true;
                        RegisterRoomBounds(forcedExit);
                        exitRoomSpawned = true;
                    }
                    else
                    {
                        Destroy(forcedExit);
                    }
                }
            }
        }

        // 4. Varredura final de segurança: NENHUMA saída pode ficar aberta para o vazio
        ConnectionPoint[] finalSweepCPs = SortByPosition(FindObjectsByType<ConnectionPoint>(FindObjectsSortMode.None)); 
        foreach (var cp in finalSweepCPs)
        {
            if (cp != null && cp.pointType == ConnectionPoint.PointType.Saida && !cp.isOccupied)
            {
                // Protege a sala inicial (Start Room / Safe Room): nenhuma de suas saídas deve receber becos
                string rootName = cp.transform.root != null ? cp.transform.root.gameObject.name : "";
                if (rootName.Contains("Safe") || (startRoomPrefab != null && rootName.Contains(startRoomPrefab.name))) continue;

                TrySpawnDeadEnd(cp);
            }
        }

        Debug.Log($"[LevelGenerator] Geração Completa! ExitRoom: {(exitRoomSpawned ? "✅" : "❌")}");
        yield return new WaitForSeconds(extraLoadDelay);

        TriggerItemSpawning();
        TrySpawnScripturePageInDungeon();

        EnsureSafeRoomExitUnobstructed();
        if (useGlobalAntiVoid6x6) GenerateGlobalAntiVoid6x6();
        BakeGlobalNavMesh();

        if (BarrierCounterUI.Instance != null)
            BarrierCounterUI.Instance.UpdateDisplay();

        if (GameManager.instance != null)
            GameManager.instance.OnLevelReady(playerSpawnPoint);
    }

    // =========================================================
    // SPAWN DE SALAS ESPECIAIS (SUPORTE A TRANSIÇÃO E CHECAGEM DE OVERLAP)
    // =========================================================

    bool TrySpawnSpecialRoom(GameObject prefab, ConnectionPoint targetOutput, string label, bool useTransition = true)
    {
        return TrySpawnSpecialRoom(prefab, targetOutput, label, useTransition, out _);
    }

    bool TrySpawnSpecialRoom(GameObject prefab, ConnectionPoint targetOutput, string label, bool useTransition, out GameObject spawnedRoom)
    {
        spawnedRoom = null;
        if (prefab == null || targetOutput == null) return false;

        GameObject sourceRoom = targetOutput.transform.root.gameObject;

        // 1. Tenta posicionar a sala especial COM um corredor de transição para evitar colisão
        if (useTransition && transitionRoomPrefabs != null && transitionRoomPrefabs.Count > 0)
        {
            List<GameObject> shuffledTransitions = ShuffledCopy(transitionRoomPrefabs);
            foreach (GameObject transPrefab in shuffledTransitions)
            {
                if (transPrefab == null) continue;

                GameObject transitionRoom = Instantiate(transPrefab);
                SanitizeTransitionRoom(transitionRoom);
                ConnectionPoint[] transCPs = transitionRoom.GetComponentsInChildren<ConnectionPoint>();
                ConnectionPoint transEntrada = transCPs.FirstOrDefault(cp => cp.pointType == ConnectionPoint.PointType.Entrada && !cp.isOccupied);
                ConnectionPoint transSaida   = transCPs.FirstOrDefault(cp => cp.pointType == ConnectionPoint.PointType.Saida && !cp.isOccupied);

                if (transEntrada == null || transSaida == null)
                {
                    Destroy(transitionRoom);
                    continue;
                }

                transSaida.connectionTag = targetOutput.connectionTag;
                AlignRooms(targetOutput.transform, transEntrada.transform);

                if (HasOverlapWithExistingRooms(transitionRoom, excludeRoom: sourceRoom))
                {
                    Destroy(transitionRoom);
                    continue;
                }

                // Tenta conectar a sala especial na saída da transição
                GameObject roomWithTrans = Instantiate(prefab);
                ConnectionPoint entradaTrans = GetInputPoint(roomWithTrans, transSaida.connectionTag, transSaida.transform);

                if (entradaTrans == null)
                {
                    Destroy(roomWithTrans);
                    Destroy(transitionRoom);
                    continue;
                }

                AlignRooms(transSaida.transform, entradaTrans.transform);

                if (HasOverlapWithExistingRooms(roomWithTrans, excludeRoom: transitionRoom))
                {
                    Destroy(roomWithTrans);
                    Destroy(transitionRoom);
                    continue;
                }

                // SUCESSO com transição!
                targetOutput.isOccupied = true;
                transEntrada.isOccupied = true;
                transSaida.isOccupied = true;
                entradaTrans.isOccupied = true;

                RegisterRoomBounds(transitionRoom);
                RegisterRoomBounds(roomWithTrans);
                spawnedRoom = roomWithTrans;

                Debug.Log($"[LevelGenerator] ✅ {label} criado (com corredor de transição).");
                return true;
            }
        }

        // 2. Conexão direta sem transição (fallback)
        GameObject directRoom = Instantiate(prefab);
        ConnectionPoint entradaDirect = GetInputPoint(directRoom, targetOutput.connectionTag, targetOutput.transform);

        if (entradaDirect == null)
        {
            Destroy(directRoom);
            Debug.LogWarning($"[LevelGenerator] '{label}' não tem Entrada. Descartando.");
            return false;
        }

        AlignRooms(targetOutput.transform, entradaDirect.transform);

        if (HasOverlapWithExistingRooms(directRoom, excludeRoom: sourceRoom))
        {
            Destroy(directRoom);
            Debug.Log($"[LevelGenerator] ⚠️ '{label}' sobrepôs. Tentando próxima saída...");
            return false;
        }

        targetOutput.isOccupied = true;
        entradaDirect.isOccupied = true;
        RegisterRoomBounds(directRoom);
        spawnedRoom = directRoom;

        Debug.Log($"[LevelGenerator] ✅ {label} criado (conexão direta).");
        return true;
    }

    /// <summary>
    /// Retorna a chance do Mercador baseada na fase/round atual:
    /// Fase 1: 10%, Fase 2: 20%, Fase 3: 30%, Fase 4 (Boss): 0%.
    /// </summary>
    public float GetMerchantChanceForCurrentPhase()
    {
        int level = (RunManager.instance != null) ? RunManager.instance.currentLevel : 1;
        switch (level)
        {
            case 1:
                return merchantChancePhase1;
            case 2:
                return merchantChancePhase2;
            case 3:
                return merchantChancePhase3;
            default:
                return 0f; // Boss round ou além não gera mercador
        }
    }

    bool TrySpawnMerchantRoom(ConnectionPoint targetOutput)
    {
        if (merchantRoomPrefab == null || merchantPrefab == null) return false;

        // Se o Mercador já apareceu ou já teve a sala gerada nesta run inteira:
        if (RunManager.instance != null && (RunManager.instance.hasSpawnedMerchantThisRun || RunManager.instance.hasCompletedPactThisRun))
        {
            Debug.Log("[LevelGenerator] 🚫 O Mercador já foi gerado nesta run (limite estrito: 1x por run). Sala cancelada.");
            return false;
        }

        // Se o pacto já foi realizado nesta run (via MerchantUIController ou PlayerHealth):
        if (MerchantUIController.HasInstance && MerchantUIController.Instance.HasMadePactInRun)
        {
            Debug.Log("[LevelGenerator] 🚫 Pacto já realizado nesta run. Sala do Mercador cancelada.");
            return false;
        }

        PlayerHealth p = Object.FindFirstObjectByType<PlayerHealth>();
        if (p != null && p.hasPactCorrupted)
        {
            Debug.Log("[LevelGenerator] 🚫 Sangue já corrompido por pacto nesta run. Sala do Mercador cancelada.");
            return false;
        }

        GameObject room = Instantiate(merchantRoomPrefab);
        ConnectionPoint entrada = GetInputPoint(room, targetOutput.connectionTag);

        if (entrada == null)
        {
            Destroy(room);
            return false;
        }

        AlignRooms(targetOutput.transform, entrada.transform);

        if (HasOverlapWithExistingRooms(room, excludeRoom: targetOutput.transform.root.gameObject))
        {
            Destroy(room);
            return false;
        }

        targetOutput.isOccupied = true;
        entrada.isOccupied = true;
        RegisterRoomBounds(room);

        Transform spawnPoint = FindNamedChild(room.transform, "Merchant_SpawnPoint");
        if (spawnPoint != null)
            Instantiate(merchantPrefab, spawnPoint.position, spawnPoint.rotation);

        if (RunManager.instance != null)
        {
            RunManager.instance.hasSpawnedMerchantThisRun = true;
        }

        Debug.Log("[LevelGenerator] ✅ Sala do Mercador criada (única da run inteira).");
        return true;
    }

    bool TrySpawnDeadEndOrAnomaly(ConnectionPoint targetOutput)
    {
        if (targetOutput == null || targetOutput.isOccupied) return false;

        // Se ainda não gerou a Sala de Anomalia e passou na chance, tenta gerar
        if (!anomalyRoomSpawned && mapRng.NextDouble() < anomalyRoomChance)
        {
            if (TrySpawnAnomalyRoom(targetOutput))
            {
                anomalyRoomSpawned = true;
                return true;
            }
        }

        return TrySpawnDeadEnd(targetOutput);
    }

    bool TrySpawnDeadEnd(ConnectionPoint targetOutput)
    {
        if (targetOutput == null || targetOutput.isOccupied) return false;

        List<GameObject> candidates = new List<GameObject>();
        if (deadEndPrefabs != null)
        {
            candidates.AddRange(deadEndPrefabs.Where(p => p != null));
        }
        if (deadEndPrefab != null && !candidates.Contains(deadEndPrefab))
        {
            candidates.Add(deadEndPrefab);
        }

        if (candidates.Count > 0)
        {
            List<GameObject> shuffled = ShuffledCopy(candidates);

            // Tenta encaixe direto sem transição (becos nunca usam transição para não alongar nem colidir)
            foreach (GameObject p in shuffled)
            {
                if (TrySpawnSpecialRoom(p, targetOutput, "Beco Sem Saída", false, out GameObject spawnedDeadEnd))
                {
                    SanitizeDeadEndRoom(spawnedDeadEnd);
                    return true;
                }
            }
        }

        // Se nenhum prefab de beco cabe sem sobrepor outras salas da dungeon,
        // sela a porta de forma limpa no socket sem criar sobreposição!
        SealDoorwayCleanly(targetOutput);
        return true;
    }

    void SealDoorwayCleanly(ConnectionPoint cp)
    {
        if (cp == null) return;

        // A Safe Room / Start Room NUNCA deve receber blocos pretos nem tampas
        string rootName = cp.transform.root != null ? cp.transform.root.gameObject.name : "";
        if (rootName.Contains("Safe") || (startRoomPrefab != null && rootName.Contains(startRoomPrefab.name)))
        {
            cp.isOccupied = true;
            return;
        }

        cp.isOccupied = true;

        Vector3 horizontalFwd = Vector3.ProjectOnPlane(cp.transform.forward, Vector3.up);
        if (horizontalFwd.sqrMagnitude < 0.01f) horizontalFwd = Vector3.forward;
        horizontalFwd.Normalize();
        Quaternion doorRot = Quaternion.LookRotation(horizontalFwd, Vector3.up);
        Vector3 doorPos = cp.transform.position + horizontalFwd * 0.2f + Vector3.up * 2.0f;

        // Cria parede de pedra sólida para fechar o portal sem criar barreiras de combate (nunca usa barrierPrefab)
        GameObject capObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        capObj.name = "[Door_Capped_Wall] " + cp.gameObject.name;
        capObj.transform.position = doorPos;
        capObj.transform.rotation = doorRot;
        capObj.transform.localScale = new Vector3(6.0f, 6.0f, 1.2f);
        capObj.layer = cp.gameObject.layer;

        Renderer r = capObj.GetComponent<Renderer>();
        if (r != null)
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(litShader);
            m.name = "Mat_DungeonWallPlug";
            m.color = new Color(0.12f, 0.12f, 0.15f); // Tom de rocha vulcânica escura do mapa
            r.material = m;
        }

        Collider col = capObj.GetComponent<Collider>();
        if (col != null) col.isTrigger = false;

        capObj.transform.SetParent(cp.transform.root, true);
    }

    /// <summary>
    /// Sanitiza a Safe Room inicial para garantir que o jogador nunca seja bloqueado
    /// por portas, colisores residuais ou triggers de combate, e que NENHUM mob ou item invasivo apareça.
    /// </summary>
    void SanitizeStartRoom(GameObject startRoom)
    {
        if (startRoom == null) return;

        RoomController[] allRCs = startRoom.GetComponentsInChildren<RoomController>(true);
        foreach (var rc in allRCs)
        {
            if (rc == null) continue;
            rc.isSafeRoom = true;
            rc.roomCategory = RoomController.RoomCategory.SafeRoom;
            rc.minWaves = 0;
            rc.maxWaves = 0;
            rc.minEnemiesPerWave = 0;
                        rc.enemyPoolConfig = null;
            rc.doorsAreLocked = false;
            rc.isCleared = true;
            if (rc.doors != null)
            {
                foreach (var d in rc.doors)
                {
                    if (d != null)
                    {
                        d.SetActive(false);
                        Collider c = d.GetComponent<Collider>();
                        if (c != null) c.enabled = false;
                        Destroy(d);
                    }
                }
                rc.doors = new GameObject[0];
            }
            if (rc.spawnAreas != null) rc.spawnAreas.Clear();
            rc.enabled = false;
        }

        // Remove quaisquer SpawnAreas, AutoSpawnAreas ou marcações de SpawnPoint na Safe Room,
        // bem como quaisquer tampas ou blocos pretos residuais (ex: [Door_Capped_Wall])
        Transform[] allTransforms = startRoom.GetComponentsInChildren<Transform>(true);
        foreach (var t in allTransforms)
        {
            if (t == null) continue;
            if (t.CompareTag("SpawnPoint"))
            {
                t.tag = "Untagged";
            }
            string tName = t.gameObject.name.ToLower();
            if (tName.Contains("autospawnarea") || tName.Contains("spawnarea") || tName.Contains("spawn_area") ||
                tName.Contains("door_capped_wall") || tName.Contains("capped") || tName.Contains("plug"))
            {
                if (t.gameObject != startRoom)
                {
                    Destroy(t.gameObject);
                }
            }
        }

        // Remove quaisquer RoomBarriers na Safe Room
        RoomBarrier[] allBarriers = startRoom.GetComponentsInChildren<RoomBarrier>(true);
        foreach (var b in allBarriers)
        {
            if (b != null)
            {
                b.ForceLowerImmediate();
                Destroy(b.gameObject);
            }
        }

        // Desativa e destrói colisores de portas residuais (ex: 'Door' no prefab da SafeRoomFinal)
        Collider[] allCols = startRoom.GetComponentsInChildren<Collider>(true);
        foreach (var col in allCols)
        {
            if (col == null) continue;
            string colName = col.gameObject.name.ToLower();
            if (colName == "door" || colName.Contains("barrier") || colName.Contains("barreira") || colName.Contains("door_capped_wall") || colName.Contains("capped"))
            {
                col.isTrigger = true;
                col.enabled = false;
                if (col.gameObject != startRoom)
                {
                    Destroy(col.gameObject);
                }
            }
        }

        // Garante que ConnectionPoints na Safe Room não tenham colisores bloqueadores
        ConnectionPoint[] startCps = startRoom.GetComponentsInChildren<ConnectionPoint>(true);
        foreach (var cp in startCps)
        {
            if (cp == null) continue;
            Collider c = cp.GetComponent<Collider>();
            if (c != null)
            {
                c.isTrigger = true;
                c.enabled = false;
            }
            for (int i = cp.transform.childCount - 1; i >= 0; i--)
            {
                Transform ch = cp.transform.GetChild(i);
                if (ch != null && (ch.name.StartsWith("Barrier") || ch.name.StartsWith("Barreira") || ch.name.StartsWith("Door") || ch.name.StartsWith("ThornBarrier")))
                {
                    Destroy(ch.gameObject);
                }
            }
        }

// O BoxCollider da Safe Room é o chão físico da sala e deve permanecer ativo!
    }

    /// <summary>
    /// Garante que todas as saídas da Safe Room e os sockets de entrada conectados estejam 100%
    /// livres de qualquer barreira invisível, plug ou colisor residual.
    /// </summary>
    void EnsureSafeRoomExitUnobstructed()
    {
        if (startRoomInstance == null) return;

        ConnectionPoint[] startCps = startRoomInstance.GetComponentsInChildren<ConnectionPoint>(true);
        foreach (var cp in startCps)
        {
            if (cp == null) continue;
            Vector3 pos = cp.transform.position;
            Collider[] nearby = Physics.OverlapSphere(pos, 8.5f);
            foreach (var col in nearby)
            {
                if (col == null) continue;
                string colName = col.gameObject.name.ToLower();
                RoomBarrier rb = col.GetComponent<RoomBarrier>() ?? col.GetComponentInParent<RoomBarrier>();
                if (rb != null)
                {
                    rb.ForceLowerImmediate();
                    Destroy(rb.gameObject);
                    continue;
                }

                if (colName == "door" || colName.Contains("door") || colName.Contains("barrier") || colName.Contains("barreira") || colName.Contains("thornbarrier") ||
                    colName.Contains("door_capped_wall") || colName.Contains("capped") || colName.Contains("plug") ||
                    col.GetComponent<ConnectionPoint>() != null)
                {
                    col.isTrigger = true;
                    col.enabled = false;
                    if (col.gameObject != startRoomInstance && !col.gameObject.name.Contains("SafeRoomFinal"))
                    {
                        Destroy(col.gameObject);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Sanitiza salas e corredores de transição (ex: 3ways, Transition1, etc.)
    /// para garantir que NUNCA tenham inimigos, portas bloqueadas ou barreiras de combate.
    /// </summary>
    void SanitizeTransitionRoom(GameObject transitionRoom)
    {
        if (transitionRoom == null) return;

        RoomController[] allRCs = transitionRoom.GetComponentsInChildren<RoomController>(true);
        foreach (var rc in allRCs)
        {
            if (rc == null) continue;
            rc.isSafeRoom = true;
            rc.roomCategory = RoomController.RoomCategory.Contemplation;
            rc.minWaves = 0;
            rc.maxWaves = 0;
            rc.minEnemiesPerWave = 0;
                        rc.enemyPoolConfig = null;
            rc.doorsAreLocked = false;
            rc.isCleared = true;
            if (rc.doors != null)
            {
                foreach (var d in rc.doors)
                {
                    if (d != null)
                    {
                        d.SetActive(false);
                        Collider c = d.GetComponent<Collider>();
                        if (c != null) c.enabled = false;
                        Destroy(d);
                    }
                }
                rc.doors = new GameObject[0];
            }
            if (rc.spawnAreas != null) rc.spawnAreas.Clear();
            rc.enabled = false;
        }

        Transform[] allTransforms = transitionRoom.GetComponentsInChildren<Transform>(true);
        foreach (var t in allTransforms)
        {
            if (t == null) continue;
            if (t.CompareTag("SpawnPoint"))
            {
                t.tag = "Untagged";
            }
            string tName = t.gameObject.name.ToLower();
            if (tName.Contains("autospawnarea") || tName.Contains("spawnarea") || tName.Contains("spawn_area"))
            {
                Destroy(t.gameObject);
            }
        }

        RoomBarrier[] allBarriers = transitionRoom.GetComponentsInChildren<RoomBarrier>(true);
        foreach (var b in allBarriers)
        {
            if (b != null)
            {
                b.ForceLowerImmediate();
                Destroy(b.gameObject);
            }
        }

        // Garante que ConnectionPoints na transição não tenham filhos de barreira nem colisores bloqueadores
        ConnectionPoint[] transCps = transitionRoom.GetComponentsInChildren<ConnectionPoint>(true);
        foreach (var cp in transCps)
        {
            if (cp == null) continue;
            Collider c = cp.GetComponent<Collider>();
            if (c != null)
            {
                c.isTrigger = true;
                c.enabled = false;
            }
            for (int i = cp.transform.childCount - 1; i >= 0; i--)
            {
                Transform ch = cp.transform.GetChild(i);
                if (ch != null && (ch.name.StartsWith("Barrier") || ch.name.StartsWith("Barreira") || ch.name.StartsWith("Door") || ch.name.StartsWith("ThornBarrier") || ch.name.ToLower().Contains("plug") || ch.name.ToLower().Contains("capped")))
                {
                    Destroy(ch.gameObject);
                }
            }
        }

        Collider[] allCols = transitionRoom.GetComponentsInChildren<Collider>(true);
        foreach (var col in allCols)
        {
            if (col == null) continue;
            string colName = col.gameObject.name.ToLower();
            if (colName == "door" || colName.Contains("barrier") || colName.Contains("barreira") || colName.Contains("capped") || colName.Contains("plug"))
            {
                col.isTrigger = true;
                col.enabled = false;
                if (col.gameObject != transitionRoom)
                {
                    Destroy(col.gameObject);
                }
            }
        }
    }

    void SanitizeDeadEndRoom(GameObject room)
    {
        if (room == null) return;
        RoomController[] allRCs = room.GetComponentsInChildren<RoomController>(true);
        foreach (var rc in allRCs)
        {
            if (rc == null) continue;
            rc.isSafeRoom = true;
            rc.roomCategory = RoomController.RoomCategory.Contemplation;
            rc.minWaves = 0;
            rc.maxWaves = 0;
            rc.minEnemiesPerWave = 0;
                        rc.enemyPoolConfig = null;
            rc.doorsAreLocked = false;
            rc.isCleared = true;
            if (rc.doors != null)
            {
                foreach (var d in rc.doors)
                {
                    if (d != null)
                    {
                        d.SetActive(false);
                        Collider c = d.GetComponent<Collider>();
                        if (c != null) c.enabled = false;
                        Destroy(d);
                    }
                }
                rc.doors = new GameObject[0];
            }
            if (rc.spawnAreas != null) rc.spawnAreas.Clear();
            rc.enabled = false;
        }

        Transform[] allTransforms = room.GetComponentsInChildren<Transform>(true);
        foreach (var t in allTransforms)
        {
            if (t == null) continue;
            if (t.CompareTag("SpawnPoint")) t.tag = "Untagged";
            string tName = t.gameObject.name.ToLower();
            if (tName.Contains("autospawnarea") || tName.Contains("spawnarea") || tName.Contains("spawn_area"))
            {
                Destroy(t.gameObject);
            }
        }

        RoomBarrier[] allBarriers = room.GetComponentsInChildren<RoomBarrier>(true);
        foreach (var b in allBarriers)
        {
            if (b != null)
            {
                b.ForceLowerImmediate();
                Destroy(b.gameObject);
            }
        }

        Collider[] allCols = room.GetComponentsInChildren<Collider>(true);
        foreach (var col in allCols)
        {
            if (col == null) continue;
            string colName = col.gameObject.name.ToLower();
            if (colName == "door" || colName.Contains("barrier") || colName.Contains("barreira"))
            {
                col.isTrigger = true;
                col.enabled = false;
            }
        }
    }

    bool TrySpawnAnomalyRoom(ConnectionPoint targetOutput)
    {
        if (targetOutput == null || targetOutput.isOccupied) return false;

        // 1. Tenta usar o prefab dedicado se fornecido
        if (anomalyRoomPrefab != null)
        {
            if (TrySpawnSpecialRoom(anomalyRoomPrefab, targetOutput, "Sala de Anomalia", useTransition: false))
            {
                AnomalyRoomController arc = FindFirstObjectByType<AnomalyRoomController>();
                if (arc != null) ConfigureAnomalyRoom(arc.gameObject);

                NotifyAnomalyRoomSpawned(targetOutput.transform.position);
                return true;
            }
        }

        // 2. Fallback procedural: converte um DeadEnd em Sala de Anomalia
        GameObject deadEndPrefabToUse = GetRandomDeadEndPrefab();
        if (deadEndPrefabToUse == null) return false;

        GameObject room = Instantiate(deadEndPrefabToUse);
        room.name = "[Room_Anomaly] " + deadEndPrefabToUse.name;
        ConnectionPoint entrada = GetInputPoint(room, targetOutput.connectionTag, targetOutput.transform);

        if (entrada == null)
        {
            Destroy(room);
            return false;
        }

        AlignRooms(targetOutput.transform, entrada.transform);

        if (HasOverlapWithExistingRooms(room, excludeRoom: targetOutput.transform.root.gameObject))
        {
            Destroy(room);
            return false;
        }

        targetOutput.isOccupied = true;
        entrada.isOccupied = true;
        RegisterRoomBounds(room);

        // Remove barreiras na porta da sala de origem para garantir acesso 100% livre
        GameObject sourceRoom = targetOutput.transform.root.gameObject;
        if (sourceRoom != null)
        {
            Collider[] sourceCols = sourceRoom.GetComponentsInChildren<Collider>(true);
            foreach (var col in sourceCols)
            {
                if (col.gameObject.name.IndexOf("barrier", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    col.gameObject.name.IndexOf("door", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    col.gameObject.SetActive(false);
                    col.enabled = false;
                }
            }
        }

        // Remove qualquer colisor de barreira ou tampa no socket da porta
        Collider[] nearCols = Physics.OverlapSphere(targetOutput.transform.position, 6.0f);
        foreach (var col in nearCols)
        {
            if (col.gameObject.name.IndexOf("barrier", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                col.gameObject.name.IndexOf("door", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                col.gameObject.name.IndexOf("capped", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                col.gameObject.SetActive(false);
                col.enabled = false;
            }
        }

        // Configura sala 100% segura e contemplativa (sem mobs, sem barreiras travadas)
        ConfigureAnomalyRoom(room);

        NotifyAnomalyRoomSpawned(room.transform.position);
        Debug.Log("[LevelGenerator] 🌌 Sala de Anomalia biológica gerada com sucesso!");
        return true;
    }

    void ConfigureAnomalyRoom(GameObject room)
    {
        if (room == null) return;

        // 1. Garante componente AnomalyRoomController
        if (room.GetComponent<AnomalyRoomController>() == null)
        {
            room.AddComponent<AnomalyRoomController>();
        }

        // 2. Configura RoomController como 100% seguro / contemplação desativado
        RoomController[] allRCs = room.GetComponentsInChildren<RoomController>(true);
        foreach (var rc in allRCs)
        {
            if (rc == null) continue;
            rc.isSafeRoom = true;
            rc.roomCategory = RoomController.RoomCategory.Contemplation;
            rc.minWaves = 0;
            rc.maxWaves = 0;
            rc.minEnemiesPerWave = 0;
                        rc.enemyPoolConfig = null;
            rc.doorsAreLocked = false;
            rc.isCleared = true;

            if (rc.doors != null)
            {
                foreach (var d in rc.doors)
                {
                    if (d != null)
                    {
                        d.SetActive(false);
                        Collider c = d.GetComponent<Collider>();
                        if (c != null) c.enabled = false;
                        Destroy(d);
                    }
                }
                rc.doors = new GameObject[0];
            }
            if (rc.spawnAreas != null)
            {
                rc.spawnAreas.Clear();
            }
            rc.enabled = false;
        }

        // 3. Remove barreiras e colisores de portas residuais
        RoomBarrier[] allBarriers = room.GetComponentsInChildren<RoomBarrier>(true);
        foreach (var b in allBarriers)
        {
            if (b != null)
            {
                b.ForceLowerImmediate();
                Destroy(b.gameObject);
            }
        }

        Collider[] allCols = room.GetComponentsInChildren<Collider>(true);
        foreach (var col in allCols)
        {
            if (col == null) continue;
            if (col.gameObject.name.IndexOf("barrier", System.StringComparison.OrdinalIgnoreCase) >= 0 || col.gameObject.name.IndexOf("door", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                col.gameObject.SetActive(false);
                col.enabled = false;
            }
        }

        // 4. Remove quaisquer AutoSpawnArea e untag SpawnPoints para NUNCA spawnar inimigos ou itens invasivos
        Transform[] allChildren = room.GetComponentsInChildren<Transform>(true);
        foreach (var child in allChildren)
        {
            if (child == null) continue;
            if (child.CompareTag("SpawnPoint")) child.tag = "Untagged";
            string cName = child.gameObject.name.ToLower();
            if (cName.Contains("autospawnarea") || cName.Contains("spawnarea") || cName.Contains("spawn_area"))
            {
                Destroy(child.gameObject);
            }
        }
    }

    private void NotifyAnomalyRoomSpawned(Vector3 position)
    {
        // Se o jogador possui a Sonda de Fissura Mineral equipada, notifica via Eptinho
        if (EquipmentManager.Instance != null && EquipmentManager.Instance.HasAnomalySonar)
        {
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("📡 <i>[Sonda de Fissura Mineral Ativa] Ressonância de necrose anômala detectada no setor!</i>");
            }
        }
    }

    // =========================================================
    // SELEÇÃO DE PREFAB
    // =========================================================

    /// <summary>
    /// Busca um prefab da mainRoomPrefabs que:
    /// 1. Tenha um ConnectionPoint(Entrada) com a tag compatível.
    /// 2. Não tenha atingido o roomLimitPerType.
    /// Retorna null se nenhum for encontrado.
    /// </summary>
    GameObject GetCompatibleRoomPrefab(string requiredTag)
    {
        List<GameObject> valid = new List<GameObject>();
        if (mainRoomPrefabs == null) return null;

        foreach (GameObject prefab in mainRoomPrefabs)
        {
            if (prefab == null) continue;
            string prefabName = prefab.name;
            int count = roomCounts.ContainsKey(prefabName) ? roomCounts[prefabName] : 0;
            if (count >= roomLimitPerType) continue;

            // Verifica se o prefab tem pelo menos 1 ConnectionPoint(Entrada) com a tag certa
            ConnectionPoint[] cps = prefab.GetComponentsInChildren<ConnectionPoint>();
            bool hasCompatibleInput = cps.Any(cp =>
                cp.pointType == ConnectionPoint.PointType.Entrada &&
                cp.connectionTag == requiredTag &&
                !cp.isOccupied);

            if (hasCompatibleInput)
                valid.Add(prefab);
        }

        if (valid.Count == 0) return null;
        return valid[mapRng.Next(0, valid.Count)];
    }

    // =========================================================
    // REGISTRO DE SAÍDAS
    // =========================================================

    /// <summary>
    /// Coleta todos os ConnectionPoints(Saida) de uma sala instanciada e os
    /// adiciona à fila openOutputs.
    /// Se isStartRoom == true, pula a saída marcada como West (Nave/Crash Site).
    /// </summary>
    void RegisterOutputPoints(GameObject room, bool isStartRoom)
    {
        ConnectionPoint[] allCPs = room.GetComponentsInChildren<ConnectionPoint>();
        List<ConnectionPoint> outputs = allCPs
            .Where(cp => cp.pointType == ConnectionPoint.PointType.Saida && !cp.isOccupied)
            .ToList();

        if (isStartRoom && outputs.Count > 0)
        {
            // Na Safe Room / Start Room, apenas UMA saída é aberta inicialmente para o caminho principal.
            // As demais saídas da sala inicial NÃO devem receber salas nem becos.
            List<ConnectionPoint> validStart = outputs
                .Where(cp => !cp.gameObject.name.Contains("West") && !cp.gameObject.name.Contains("Nave"))
                .ToList();

            ConnectionPoint chosenStartOutput = null;
            // Preferência pela saída frontal principal ("CP_Exit") para que o jogador sempre saia pelo portal frontal
            if (validStart.Count > 0)
            {
                chosenStartOutput = validStart.FirstOrDefault(cp => cp.gameObject.name == "CP_Exit") ?? validStart[0];
            }
            else if (outputs.Count > 0)
            {
                chosenStartOutput = outputs.FirstOrDefault(cp => cp.gameObject.name == "CP_Exit") ?? outputs[0];
            }

            if (chosenStartOutput != null)
                openOutputs.Add(chosenStartOutput);

            // Na Safe Room, as outras saídas permanecem totalmente abertas e sem blocos pretos nem tampas artificiais.
            // Apenas marcamos como ocupadas para que o gerador não tente ramificar a dungeon nelas.
            foreach (var op in outputs)
            {
                if (op != chosenStartOutput)
                {
                    op.isOccupied = true;
                    // SafeRoom1 NÃO usa tampas nem blocos pretos (SealDoorwayCleanly).
                }
            }
        }
        else
        {
            openOutputs.AddRange(outputs);
        }
    }

    // =========================================================
    // ALINHAMENTO
    // =========================================================

    /// <summary>
    /// Alinha a sala que contém socketB de modo que socketB coincida com socketA
    /// no plano XZ, com os forwards opostos (as salas se "encaixam" pela boca dos sockets).
    ///
    /// O eixo Y é IGNORADO no delta de posição: todas as salas ficam ancoradas em
    /// roomFloorY independentemente da altura local dos sockets no prefab.
    /// Isso evita que diferenças de pivot entre modelos façam uma sala flutuar ou afundar.
    /// </summary>
    void AlignRooms(Transform socketA, Transform socketB)
    {
        if (socketA == null || socketB == null)
        {
            Debug.LogError("[LevelGenerator] AlignRooms: um dos sockets é null!");
            return;
        }

        Transform roomA = socketA.root;
        Transform roomB = socketB.root;

        // 1. Rotação: alinha no plano horizontal (XZ), garantindo 0° de Pitch e Roll (sala 100% nivelada)
        Vector3 fwdA = socketA.forward;
        fwdA.y = 0f;
        if (fwdA.sqrMagnitude < 0.0001f) fwdA = Vector3.forward;
        fwdA.Normalize();

        Vector3 fwdB = socketB.forward;
        fwdB.y = 0f;
        if (fwdB.sqrMagnitude < 0.0001f) fwdB = Vector3.forward;
        fwdB.Normalize();

        Quaternion targetRotation = Quaternion.LookRotation(-fwdA, Vector3.up);
        Quaternion currentSocketBRot = Quaternion.LookRotation(fwdB, Vector3.up);
        Quaternion correctionRotation = targetRotation * Quaternion.Inverse(currentSocketBRot);
        roomB.rotation = correctionRotation * roomB.rotation;

        // Força rotação perfeitamente horizontal (apenas Yaw no eixo Y)
        Vector3 euler = roomB.eulerAngles;
        roomB.rotation = Quaternion.Euler(0f, euler.y, 0f);

        // 2. Posição XZ: alinha os sockets horizontalmente
        Vector3 delta = socketA.position - socketB.position;
        roomB.position += new Vector3(delta.x, 0f, delta.z);

        // 3. Posição Y: alinha o nível exato do chão dos dois sockets
        ConnectionPoint cpA = socketA.GetComponent<ConnectionPoint>();
        ConnectionPoint cpB = socketB.GetComponent<ConnectionPoint>();

        float floorYA = (cpA != null) ? cpA.GetFloorWorldY() : socketA.position.y;
        float floorYB = (cpB != null) ? cpB.GetFloorWorldY() : socketB.position.y;

        float deltaY = floorYA - floorYB;
        roomB.position += new Vector3(0f, deltaY, 0f);
    }

    // =========================================================
    // HELPERS DE BUSCA
    // =========================================================

    /// <summary>
    /// Retorna o melhor ConnectionPoint(Entrada) disponível para conectar com o socket de origem.
    ///
    /// Se o prefab tiver apenas 1 Entrada, retorna ela diretamente.
    /// Se tiver múltiplas Entradas (candidatas), escolhe a que exige MENOS rotação para se
    /// alinhar com o socket de origem — ou seja, a cujo forward é mais oposto ao forward do socket.
    ///
    /// Isso permite prefabs com 2+ posições de entrada possíveis, onde o gerador escolhe
    /// automaticamente a mais natural para cada conexão.
    /// </summary>
    ConnectionPoint GetInputPoint(GameObject room, string tag, Transform incomingSocket = null)
    {
        var candidates = room.GetComponentsInChildren<ConnectionPoint>()
            .Where(cp =>
                cp.pointType == ConnectionPoint.PointType.Entrada &&
                cp.connectionTag == tag &&
                !cp.isOccupied)
            .ToList();

        if (candidates.Count == 0) return null;
        if (candidates.Count == 1 || incomingSocket == null) return candidates[0];

        // Escolhe a Entrada cujo forward é mais oposto ao forward do socket de saída.
        // O AlignRooms vai rotacionar a sala para que os dois se oponham — quanto mais
        // alinhados já estiverem, menos rotação é necessária e mais natural fica o layout.
        ConnectionPoint best = null;
        float bestDot = float.MinValue;

        foreach (var cp in candidates)
        {
            // Queremos: cp.forward ≈ -incomingSocket.forward (opostos = encaixe perfeito)
            float dot = Vector3.Dot(cp.transform.forward, -incomingSocket.forward);
            if (dot > bestDot)
            {
                bestDot = dot;
                best = cp;
            }
        }

        return best;
    }

    /// <summary>Retorna o primeiro ConnectionPoint(Saida) não ocupado com a tag especificada.</summary>
    ConnectionPoint GetFirstOutputPoint(GameObject room, string tag)
    {
        return room.GetComponentsInChildren<ConnectionPoint>()
            .FirstOrDefault(cp =>
                cp.pointType == ConnectionPoint.PointType.Saida &&
                cp.connectionTag == tag &&
                !cp.isOccupied);
    }

    /// <summary>Encontra um filho pelo nome exato (para Player_StartPoint e Merchant_SpawnPoint).</summary>
    Transform FindNamedChild(Transform parent, string childName)
    {
        return parent.GetComponentsInChildren<Transform>()
            .FirstOrDefault(t => t.name == childName);
    }

    // =========================================================
    // ANTI-SOBREPOSIÇÃO
    // =========================================================

    /// <summary>
    /// Calcula o Bounds combinado de todos os Renderers da sala.
    /// Retorna Bounds zerado se não houver renderers (sala invisível/vazia).
    /// </summary>
    Bounds GetRoomBounds(GameObject room)
    {
        Renderer[] renderers = room.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds();

        Bounds combined = new Bounds();
        bool init = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || !r.enabled) continue;
            if (r.gameObject.name.IndexOf("barrier", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                r.gameObject.name.IndexOf("door", System.StringComparison.OrdinalIgnoreCase) >= 0)
                continue;

            if (!init)
            {
                combined = r.bounds;
                init = true;
            }
            else
            {
                combined.Encapsulate(r.bounds);
            }
        }
        return combined;
    }

    /// <summary>Registra os bounds da sala como área ocupada para checagens futuras.</summary>
    void RegisterRoomBounds(GameObject room)
    {
        Bounds b = GetRoomBounds(room);
        // Só registra se tem volume real (evita entrar com bounds nulo)
        if (b.size.sqrMagnitude > 0f)
            placedRoomBounds.Add((room, b));
    }

    public float GetFarthestRoomDistance(Vector3 origin)
    {
        float farthestDistance = 0f;
        Vector2 originXZ = new Vector2(origin.x, origin.z);

        foreach (var entry in placedRoomBounds)
        {
            if (entry.room == null) continue;

            Vector3 minimum = entry.bounds.min;
            Vector3 maximum = entry.bounds.max;
            for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
            {
                float x = (cornerIndex & 1) == 0 ? minimum.x : maximum.x;
                float z = (cornerIndex & 2) == 0 ? minimum.z : maximum.z;
                farthestDistance = Mathf.Max(
                    farthestDistance,
                    Vector2.Distance(originXZ, new Vector2(x, z)));
            }
        }

        return farthestDistance;
    }

    /// <summary>
    /// Retorna true se os bounds da sala se sobrepõem com alguma sala já confirmada.
    /// O overlapTolerance encolhe o bounds antes de testar, permitindo que paredes
    /// encostem sem disparar um falso positivo.
    ///
    /// excludeRoom: ignora este GameObject na checagem (usado para não rejeitar
    /// salas que encostam em seu vizinho direto por design).
    /// </summary>
    bool HasOverlapWithExistingRooms(GameObject room, GameObject excludeRoom = null, GameObject secondExcludeRoom = null)
    {
        Bounds b = GetRoomBounds(room);
        if (b.size.sqrMagnitude == 0f) return false;

        // Encolhe para aceitar paredes tocando, mas rejeitar penetração real
        b.Expand(-overlapTolerance);

        foreach (var entry in placedRoomBounds)
        {
            // Pula o vizinho direto — ele encosta por design, não é colisão real
            if (excludeRoom != null && entry.room == excludeRoom) continue;
            if (secondExcludeRoom != null && entry.room == secondExcludeRoom) continue;
            if (b.Intersects(entry.bounds)) return true;
        }
        return false;
    }

    // Ordena objetos da cena pela posição: primeiro pela distância até o centro do mapa,
    // depois por x e por z (para desempatar). Assim a ordem não depende da memória.
    private static T[] SortByPosition<T>(T[] items) where T : Component
    {
        return items
            .OrderBy(i => i.transform.position.magnitude)
            .ThenBy(i => i.transform.position.x)
            .ThenBy(i => i.transform.position.z)
            .ToArray();
    }

    /// <summary>
    /// Retorna uma cópia embaralhada da lista sem modificar a original.
    /// Usada para tentar todas as transições em ordem aleatória antes de desistir.
    /// </summary>
    List<T> ShuffledCopy<T>(List<T> source)
    {
        List<T> copy = new List<T>(source);
        for (int i = copy.Count - 1; i > 0; i--)
        {
            int j = mapRng.Next(0, i + 1);
            T tmp = copy[i]; copy[i] = copy[j]; copy[j] = tmp;
        }
        return copy;
    }

    // =========================================================
    // KIT MODULAR 6x6 — FLUXO DIRECIONAL E ANTI-VOID GLOBAL
    // =========================================================

    private ConnectionPoint PickNextOpenOutput()
    {
        if (openOutputs == null || openOutputs.Count == 0) return null;

        if (!preferForwardRightFlow)
        {
            int rndIdx = mapRng.Next(0, openOutputs.Count);
            ConnectionPoint picked = openOutputs[rndIdx];
            openOutputs.RemoveAt(rndIdx);
            return picked;
        }

        // Filtra saídas que apontam para trás (-X) se houver qualquer outra opção válida
        List<int> candidates = new List<int>();
        for (int i = 0; i < openOutputs.Count; i++)
        {
            ConnectionPoint cp = openOutputs[i];
            if (cp == null) continue;
            if (blockWestwardBacktrack && Vector3.Dot(cp.transform.forward, Vector3.right) < -0.5f)
                continue;
            candidates.Add(i);
        }

        if (candidates.Count == 0)
        {
            for (int i = 0; i < openOutputs.Count; i++)
                if (openOutputs[i] != null) candidates.Add(i);
        }

        if (candidates.Count == 0)
        {
            openOutputs.Clear();
            return null;
        }

        // Pontuação direcional: +X (Direita) > +Z (Cima/Frente) > -Z (Baixo) > -X (Esquerda),
        // com leve bônus para saídas na fronteira mais avançada + ruído determinístico da seed
        int bestIdx = candidates[0];
        float bestScore = float.NegativeInfinity;
        Vector3 origin = startRoomInstance != null ? startRoomInstance.transform.position : Vector3.zero;

        foreach (int idx in candidates)
        {
            ConnectionPoint cp = openOutputs[idx];
            Vector3 fwd = cp.transform.forward;
            Vector3 rel = cp.transform.position - origin;

            float dirScore = Vector3.Dot(fwd, Vector3.right) * 1.35f
                           + Vector3.Dot(fwd, Vector3.forward) * 0.90f;
            float frontierBonus = (rel.x * 0.025f) + (rel.z * 0.015f);
            float jitter = (float)(mapRng.NextDouble() * 0.65);

            float total = dirScore + frontierBonus + jitter;
            if (total > bestScore)
            {
                bestScore = total;
                bestIdx = idx;
            }
        }

        ConnectionPoint chosen = openOutputs[bestIdx];
        openOutputs.RemoveAt(bestIdx);
        return chosen;
    }

    /// <summary>
    /// Preenche todas as células vazias do grid 6x6 ao redor do andar inteiro gerado
    /// usando Tile_00_Paredao_Cheio, formando um terreno contínuo sem void e sem sobreposição entre salas.
    /// </summary>
    private void GenerateGlobalAntiVoid6x6()
    {
        if (antiVoidTilePrefab == null)
        {
            Debug.LogWarning("[LevelGenerator] useGlobalAntiVoid6x6 ativo, mas antiVoidTilePrefab não está atribuído!");
            return;
        }

        if (globalAntiVoidContainer != null)
            Destroy(globalAntiVoidContainer);

        float cellSize = Mathf.Max(1f, antiVoidTileSize);
        Vector3 gridOrigin = startRoomInstance != null ? startRoomInstance.transform.position : Vector3.zero;
        gridOrigin.y = roomFloorY;

        HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();

        // 1) Registra todas as células exatas de qualquer sala modular que tenha container "Tiles"
        List<GameObject> allRooms = new List<GameObject>();
        if (startRoomInstance != null) allRooms.Add(startRoomInstance);
        for (int i = 0; i < placedRoomBounds.Count; i++)
        {
            if (placedRoomBounds[i].room != null && !allRooms.Contains(placedRoomBounds[i].room))
                allRooms.Add(placedRoomBounds[i].room);
        }

        foreach (GameObject room in allRooms)
        {
            if (room == null) continue;
            Transform tilesChild = room.transform.Find("Tiles");
            if (tilesChild != null && tilesChild.childCount > 0)
            {
                for (int t = 0; t < tilesChild.childCount; t++)
                {
                    Vector3 wp = tilesChild.GetChild(t).position;
                    int gx = Mathf.RoundToInt((wp.x - gridOrigin.x) / cellSize);
                    int gz = Mathf.RoundToInt((wp.z - gridOrigin.z) / cellSize);
                    occupied.Add(new Vector2Int(gx, gz));
                }
            }
            else
            {
                // Fallback seguro para salas legadas ou sem pasta "Tiles": cobre todo o Bounds horizontal
                Bounds b = GetRoomBounds(room);
                int minX = Mathf.FloorToInt((b.min.x - gridOrigin.x) / cellSize);
                int maxX = Mathf.CeilToInt((b.max.x - gridOrigin.x) / cellSize);
                int minZ = Mathf.FloorToInt((b.min.z - gridOrigin.z) / cellSize);
                int maxZ = Mathf.CeilToInt((b.max.z - gridOrigin.z) / cellSize);
                for (int gx = minX; gx <= maxX; gx++)
                    for (int gz = minZ; gz <= maxZ; gz++)
                        occupied.Add(new Vector2Int(gx, gz));
            }
        }

        if (occupied.Count == 0) return;

        // 2) Expande `antiVoidRings` anéis ao redor do conjunto inteiro de salas (zero sobreposição!)
        HashSet<Vector2Int> antiVoidCells = new HashSet<Vector2Int>();
        int rings = Mathf.Clamp(antiVoidRings, 1, 5);
        foreach (var c in occupied)
        {
            for (int dx = -rings; dx <= rings; dx++)
            {
                for (int dz = -rings; dz <= rings; dz++)
                {
                    var cand = new Vector2Int(c.x + dx, c.y + dz);
                    if (!occupied.Contains(cand))
                        antiVoidCells.Add(cand);
                }
            }
        }

        globalAntiVoidContainer = new GameObject("Global_AntiVoid_6x6");
        globalAntiVoidContainer.transform.position = gridOrigin;

        foreach (var c in antiVoidCells)
        {
            Vector3 pos = gridOrigin + new Vector3(c.x * cellSize, 0f, c.y * cellSize);
            GameObject tile = Instantiate(antiVoidTilePrefab, pos, Quaternion.identity, globalAntiVoidContainer.transform);
            tile.name = $"AV_{c.x}_{c.y}";
            // Remove colliders dos blocos puramente visuais externos pra não sujar física/NavMesh
            foreach (var col in tile.GetComponentsInChildren<Collider>())
                Destroy(col);
        }

        // Combina todos os blocos externos em batch estático (ótimo desempenho de GPU)
        StaticBatchingUtility.Combine(globalAntiVoidContainer);
        Debug.Log($"[LevelGenerator] 🧱 Anti-Void Global 6x6: {antiVoidCells.Count} blocos preenchidos ({rings * cellSize:F0}m) ao redor de {occupied.Count} células jogáveis.");
    }

    // =========================================================
    // RUNTIME NAVMESH BAKING
    // =========================================================

    [Header("NavMesh Debug Options")]
    [Tooltip("Se desabilitado, não gera o NavMesh global em runtime.")]
    public bool useNavMesh = true;

    [Tooltip("Se desabilitado, desativa a contenção nos limites do NavMesh para todos os inimigos.")]
    public bool useNavMeshConstraint = true;

    [Header("NavMesh Runtime Baking")]
    [Tooltip("Ângulo máximo de rampa walkable (graus). " +
             "35° evita que o NavMesh suba na base inclinada de paredes orgânicas de IA.")]
    [Range(20f, 60f)]
    public float navMeshSlope = 35f;

    [Tooltip("Altura máxima de degrau que o agente transpõe (metros). " +
             "0.22m evita saltar bordas de parede mantendo juntas de piso fluidas.")]
    [Range(0.1f, 1f)]
    public float navMeshStepHeight = 0.22f;

    [Tooltip("Raio do agente para o bake (metros). " +
             "0.45m casa com o colisor do player e mantém margem segura das paredes.")]
    [Range(0.05f, 0.8f)]
    public float navMeshAgentRadius = 0.45f;

    [Tooltip("Se ativo, desativa automaticamente MeshColliders orgânicos redundantes em salas que já possuem Colliders/CleanColliders (BoxColliders limpos) antes de assar o NavMesh.")]
    public bool disableRedundantRoomMeshColliders = true;

    [Tooltip("Tamanho do voxel de amostragem (metros). " +
             "Regra: AgentRadius / 3 = resolução ideal. Menor = mais preciso.")]
    [Range(0.03f, 0.2f)]
    public float navMeshVoxelSize = 0.15f;

    [Tooltip("Área mínima de regiões isoladas do NavMesh (m²). " +
             "Regiões menores são removidas. Valor baixo preserva passagens estreitas.")]
    [Range(0f, 2f)]
    public float navMeshMinRegionArea = 0.05f;

    /// <summary>
    /// Assa a malha de navegação global usando NavMeshBuilder diretamente.
    /// Isso dá controle total sobre Slope, StepHeight, VoxelSize e AgentRadius
    /// — parâmetros que o NavMeshSurface não expõe via script.
    ///
    /// Usa o agent type Humanoid (ID 0) para manter compatibilidade com o
    /// NavMeshAgent do player sem precisar trocar o agent type.
    /// </summary>
    private void TriggerItemSpawning()
    {
        ItemSpawner itemSpawner = FindFirstObjectByType<ItemSpawner>();
        if (itemSpawner == null)
        {
            itemSpawner = gameObject.AddComponent<ItemSpawner>();
            Debug.Log("[LevelGenerator] ItemSpawner nao encontrado na cena. Adicionado automaticamente.");
        }
        itemSpawner.SpawnItems();
    }

    /// <summary>
    /// Spawna o Caderno do Pesquisador no chão da Safe Room caso o jogador ainda não o tenha encontrado.
    /// Fica alguns passos à frente do spawn inicial do jogador.
    /// </summary>
    private void TrySpawnResearcherBookInStartRoom(GameObject startRoom)
    {
        if (startRoom == null) return;
        if (LoreManager.Instance != null && LoreManager.Instance.HasFoundResearcherBook) return;

        // Se já existe na cena, não duplica
        if (FindFirstObjectByType<ResearcherBookPickup>() != null) return;

        GameObject pickupPrefab = Resources.Load<GameObject>("Lore/ResearcherBookPickup") ?? 
                                 Resources.Load<GameObject>("ResearcherBookPickup");

        Vector3 spawnPos = Vector3.zero;
        if (playerSpawnPoint != null)
        {
            spawnPos = playerSpawnPoint.position + playerSpawnPoint.forward * 3.5f;
            spawnPos.y = roomFloorY + 0.45f;
        }

        if (pickupPrefab != null)
        {
            Instantiate(pickupPrefab, spawnPos, Quaternion.identity);
            Debug.Log($"[LevelGenerator] 📖 Caderno do Pesquisador spawnado na Safe Room em {spawnPos}!");
        }
        else
        {
            // Fallback dinâmico: cria objeto interativo no chão
            GameObject pickupGo = new GameObject("ResearcherBookPickup_Auto");
            pickupGo.transform.position = spawnPos;
            ResearcherBookPickup pickupComp = pickupGo.AddComponent<ResearcherBookPickup>();
            pickupComp.promptActionText = "Pegar Caderno do Pesquisador";

            SphereCollider sc = pickupGo.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 2.5f;

            // Luz suave indicando o item
            GameObject lightGo = new GameObject("BookLight");
            lightGo.transform.SetParent(pickupGo.transform, false);
            lightGo.transform.localPosition = Vector3.up * 0.3f;
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.85f, 0.3f);
            l.range = 3.2f;
            l.intensity = 1.8f;

            Debug.Log($"[LevelGenerator] 📖 Caderno do Pesquisador (Procedural) spawnado na Safe Room em {spawnPos}!");
        }
    }

    /// <summary>
    /// Spawna 1 página de escritura ancestral pelo chão das galerias (Dead Ends ou Anomalia) com chance balanceada.
    /// Evita que todo beco/floor tenha escritura garantida, mantendo o mistério e valor da exploração.
    /// </summary>
    private void TrySpawnScripturePageInDungeon()
    {
        if (FindFirstObjectByType<ScripturePickup>() != null) return;

        // 1. Se todas as escrituras já foram catalogadas, encerra
        if (LoreManager.Instance != null && LoreManager.Instance.GetNextUndiscoveredScripture() == null)
        {
            return;
        }

        // 2. Sorteio balanceado por floor/run: nem todo beco tem escritura
        if (mapRng.NextDouble() > scriptureSpawnChance)
        {
            Debug.Log($"[LevelGenerator] 📜 Sorteio de escritura: nenhuma página gerada nesta fase (Chance={scriptureSpawnChance:P0}).");
            return;
        }

        // Escolhe o melhor local: Sala de Anomalia ou Dead End distante
        Vector3 spawnPos = Vector3.zero;
        bool foundSpot = false;
        RoomController targetRoom = null;

        RoomController[] rooms = SortByPosition(FindObjectsByType<RoomController>(FindObjectsSortMode.None));
        var specialRooms = rooms.Where(r => r != null && (r.gameObject.name.Contains("Anomaly") || r.gameObject.name.Contains("DeadEnd") || r.gameObject.name.Contains("semsaida") || r.gameObject.name.Contains("Z Room"))).ToList();
        
        if (specialRooms.Count > 0)
        {
            targetRoom = specialRooms[mapRng.Next(0, specialRooms.Count)];
        }
        else if (rooms.Length > 2)
        {
            targetRoom = rooms[mapRng.Next(1, rooms.Length)];
        }

        if (targetRoom != null)
        {
            Vector3 center = targetRoom.transform.position;
            // Raycast para encontrar o chão FÍSICO exato do quarto, ignorando estritamente triggers aéreos (como AutoSpawnArea)
            Vector3 rayStart = new Vector3(center.x, roomFloorY + 12f, center.z);
            RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 35f, ~0, QueryTriggerInteraction.Ignore);
            float bestFloorY = float.MinValue;
            bool hitSolid = false;

            foreach (var h in hits)
            {
                if (h.collider != null && !h.collider.isTrigger)
                {
                    // Prioriza o piso físico sólido próximo ao nível do chão
                    if (h.point.y > bestFloorY && h.point.y < roomFloorY + 3.0f)
                    {
                        bestFloorY = h.point.y;
                        hitSolid = true;
                    }
                }
            }

            if (hitSolid)
            {
                spawnPos = new Vector3(center.x, bestFloorY + 0.35f, center.z);
                foundSpot = true;
            }
            else
            {
                spawnPos = new Vector3(center.x, roomFloorY + 0.35f, center.z);
                foundSpot = true;
            }
        }

        if (foundSpot)
        {
            GameObject pageGo = new GameObject("ScripturePickup_FloorPage");
            pageGo.transform.position = spawnPos;
            ScripturePickup sp = pageGo.AddComponent<ScripturePickup>();
            sp.autoCollectOnTrigger = false;
            sp.interactKey = KeyCode.E;
            sp.interactionRadius = 3.2f;
            sp.bobHeight = 0.15f;
            sp.bobSpeed = 2.2f;

            if (LoreManager.Instance != null)
            {
                sp.scriptureData = LoreManager.Instance.GetNextUndiscoveredScripture();
            }

            // Modelo visual 3D (Livro/Página de Lore ancestral)
            GameObject bookModelPrefab = Resources.Load<GameObject>("Lore/Book");
            if (bookModelPrefab != null)
            {
                GameObject bookVisual = Instantiate(bookModelPrefab, pageGo.transform);
                bookVisual.transform.localPosition = Vector3.zero;
                bookVisual.transform.localRotation = Quaternion.Euler(-15f, 0f, 15f);
                bookVisual.transform.localScale = Vector3.one * 15f;
                foreach (var c in bookVisual.GetComponentsInChildren<Collider>())
                {
                    Destroy(c);
                }
            }

            // Luz vertical mística / beacon para avistar de longe
            GameObject lightGo = new GameObject("BeaconLight");
            lightGo.transform.SetParent(pageGo.transform, false);
            lightGo.transform.localPosition = Vector3.up * 0.4f;
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.2f, 0.95f, 1f);
            l.range = 6.5f;
            l.intensity = 2.8f;

            Debug.Log($"[LevelGenerator] 📜 Página de escritura spawnada com sucesso no chão físico da dungeon em {spawnPos} (Sala: {targetRoom.gameObject.name})!");
        }
    }

    void SanitizeRoomCollidersBeforeBake()
    {
        if (!disableRedundantRoomMeshColliders) return;

        int disabledMeshColliders = 0;
        RoomController[] rooms = FindObjectsByType<RoomController>(FindObjectsSortMode.None);
        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i] == null) continue;
            disabledMeshColliders += DisableRedundantMeshCollidersOnRoom(rooms[i].gameObject);
        }

        if (startRoomInstance != null)
            disabledMeshColliders += DisableRedundantMeshCollidersOnRoom(startRoomInstance);

        if (disabledMeshColliders > 0)
        {
            Physics.SyncTransforms();
            Debug.Log($"[LevelGenerator] 🧹 {disabledMeshColliders} MeshCollider(s) orgânico(s) redundante(s) desativado(s) em salas com BoxColliders limpos.");
        }
    }

    private int DisableRedundantMeshCollidersOnRoom(GameObject roomRoot)
    {
        if (roomRoot == null) return 0;

        Transform cleanContainer = roomRoot.transform.Find("CleanColliders") ?? roomRoot.transform.Find("Colliders");
        if (cleanContainer == null) return 0;

        // Só desativa MeshColliders da sala se o container de colliders limpos realmente tiver BoxColliders sólidos ativos
        BoxCollider[] cleanBoxes = cleanContainer.GetComponentsInChildren<BoxCollider>(false);
        int solidBoxCount = 0;
        for (int i = 0; i < cleanBoxes.Length; i++)
        {
            if (cleanBoxes[i] != null && cleanBoxes[i].enabled && !cleanBoxes[i].isTrigger)
                solidBoxCount++;
        }
        if (solidBoxCount == 0) return 0;

        int disabled = 0;
        MeshCollider[] meshCols = roomRoot.GetComponentsInChildren<MeshCollider>(true);
        for (int i = 0; i < meshCols.Length; i++)
        {
            MeshCollider mc = meshCols[i];
            if (mc == null || !mc.enabled || mc.isTrigger) continue;
            if (mc.transform.IsChildOf(cleanContainer)) continue;
            if (mc.GetComponentInParent<RoomBarrier>() != null) continue;

            mc.enabled = false;
            disabled++;
        }
        return disabled;
    }

    void BakeGlobalNavMesh()
    {
        SanitizeRoomCollidersBeforeBake();
        ApplyDitherWallFadeToDungeonRooms();

        if (!useNavMesh)
        {
            Debug.Log("[LevelGenerator] 🚫 Geração de NavMesh desabilitada via Inspector.");
            if (activeNavMeshInstance.valid)
            {
                activeNavMeshInstance.Remove();
            }
            if (activeNavData != null)
            {
                Destroy(activeNavData);
                activeNavData = null;
            }
            return;
        }

        // 1. Busca as configurações base do Humanoid e aplica parâmetros relaxados
        NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0); // 0 = Humanoid
        if (settings.agentTypeID == -1)
        {
            Debug.LogWarning("[LevelGenerator] ⚠️ Agent type 'Humanoid' não encontrado. Usando settings padrão.");
            settings.agentTypeID = 0;
        }

        settings.agentSlope          = navMeshSlope;
        settings.agentClimb          = navMeshStepHeight;
        settings.agentRadius         = navMeshAgentRadius;
        settings.agentHeight         = 2.0f;
        settings.overrideVoxelSize   = true;
        settings.voxelSize           = navMeshVoxelSize;
        settings.minRegionArea       = navMeshMinRegionArea;
        // 2. Coleta TODA a geometria de colisores da cena (todas as salas instanciadas)
        var sources = new List<NavMeshBuildSource>();
        var markups = new List<NavMeshBuildMarkup>();
        NavMeshBuilder.CollectSources(
            null, ~0, NavMeshCollectGeometry.PhysicsColliders,
            0, false, markups, false, sources
        );

        // Remove geometria de objetos com NavMeshAgent (ex: o player)
        sources.RemoveAll(s =>
            s.component != null &&
            s.component.gameObject.GetComponent<NavMeshAgent>() != null
        );

        if (sources.Count == 0)
        {
            Debug.LogError("[LevelGenerator] ❌ Nenhuma geometria encontrada para assar NavMesh!");
            return;
        }

        // 3. Calcula bounds que cobrem toda a geometria coletada
        Bounds worldBounds = CalculateNavMeshBounds(sources);

        // 4. Assa a malha
        NavMeshData navData = NavMeshBuilder.BuildNavMeshData(
            settings, sources, worldBounds, Vector3.zero, Quaternion.identity
        );

        if (navData != null)
        {
            // Limpa a malha anterior da memória e do registro global do Unity para evitar acúmulo de NavMeshes fantasmas
            if (activeNavMeshInstance.valid)
            {
                activeNavMeshInstance.Remove();
            }
            if (activeNavData != null)
            {
                Destroy(activeNavData);
            }

            navData.name = "RuntimeGlobalNavMesh";
            activeNavData = navData;
            activeNavMeshInstance = NavMesh.AddNavMeshData(navData);
            Debug.Log($"[LevelGenerator] ✅ NavMesh global assado! " +
                      $"Slope={navMeshSlope}° StepHeight={navMeshStepHeight}m " +
                      $"Radius={navMeshAgentRadius}m VoxelSize={navMeshVoxelSize}m " +
                      $"({sources.Count} fontes de geometria)");
        }
        else
        {
            Debug.LogError("[LevelGenerator] ❌ NavMeshBuilder.BuildNavMeshData retornou null!");
        }
    }

    void OnDestroy()
    {
        CleanupRuntimeDitherMaterials();
        if (activeNavMeshInstance.valid)
        {
            activeNavMeshInstance.Remove();
        }
        if (activeNavData != null)
        {
            Destroy(activeNavData);
        }
    }

    private void CleanupRuntimeDitherMaterials()
    {
        foreach (var kvp in runtimeDitherMaterialCache)
        {
            if (kvp.Value != null)
            {
                Destroy(kvp.Value);
            }
        }
        runtimeDitherMaterialCache.Clear();
    }

    /// <summary>
    /// Aplica o shader Custom/DitherWall_URP (mesmo efeito pontilhado da Base) em paredes altas
    /// das salas da dungeon para evitar que malhas altas/ocas bloqueiem a visão do jogador.
    /// </summary>
    private void ApplyDitherWallFadeToDungeonRooms()
    {
        if (!applyDitherWallFadeToDungeonRooms) return;

        Shader ditherShader = dungeonDitherWallShader != null
            ? dungeonDitherWallShader
            : Shader.Find("Custom/DitherWall_URP");

        if (ditherShader == null)
        {
            Debug.LogWarning("[LevelGenerator] Shader 'Custom/DitherWall_URP' não encontrado — pulando dither fade das paredes da dungeon.");
            return;
        }

        HashSet<GameObject> roomRoots = new HashSet<GameObject>();
        if (startRoomInstance != null) roomRoots.Add(startRoomInstance);
        for (int i = 0; i < placedRoomBounds.Count; i++)
        {
            if (placedRoomBounds[i].room != null)
                roomRoots.Add(placedRoomBounds[i].room);
        }

        RoomController[] allRooms = Object.FindObjectsByType<RoomController>(FindObjectsSortMode.None);
        for (int i = 0; i < allRooms.Length; i++)
        {
            if (allRooms[i] != null)
                roomRoots.Add(allRooms[i].transform.root != null ? allRooms[i].transform.root.gameObject : allRooms[i].gameObject);
        }

        int convertedRenderers = 0;
        foreach (GameObject root in roomRoots)
        {
            if (root == null) continue;
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                MeshRenderer mr = renderers[r];
                if (mr == null) continue;
                if (ShouldSkipRendererForDither(mr)) continue;

                // Só aplica em malhas que realmente se elevam acima da cintura (paredes/pilares/salas inteiras)
                Bounds b = mr.bounds;
                if (b.size.y < 1.8f && b.max.y < roomFloorY + 2.0f) continue;

                Material[] mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0) continue;

                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material src = mats[m];
                    if (!IsEligibleOpaqueWallMaterial(src)) continue;

                    Material ditherMat = GetOrCreateDitherMaterial(src, ditherShader);
                    if (ditherMat != null)
                    {
                        mats[m] = ditherMat;
                        changed = true;
                    }
                }

                if (changed)
                {
                    mr.sharedMaterials = mats;
                    convertedRenderers++;
                }
            }
        }

        if (convertedRenderers > 0)
        {
            Debug.Log($"[LevelGenerator] 🌫️ Dither Wall Fade aplicado em {convertedRenderers} malha(s) de salas da dungeon ({runtimeDitherMaterialCache.Count} materiais em cache).");
        }
    }

    private bool ShouldSkipRendererForDither(MeshRenderer mr)
    {
        if (mr.GetComponentInParent<RoomBarrier>() != null) return true;
        if (mr.GetComponentInParent<DummyHealth>() != null) return true;
        if (mr.GetComponentInParent<ShardSwarmHealth>() != null) return true;
        if (mr.GetComponentInParent<PlayerHealth>() != null) return true;
        if (mr.GetComponentInParent<NextLevelTrigger>() != null) return true;

        string lowerName = mr.gameObject.name.ToLowerInvariant();
        if (lowerName.Contains("barrier") || lowerName.Contains("barreira") ||
            lowerName.Contains("portal") || lowerName.Contains("pickup") ||
            lowerName.Contains("vfx") || lowerName.Contains("shadow") ||
            lowerName.Contains("decal"))
        {
            return true;
        }
        return false;
    }

    private bool IsEligibleOpaqueWallMaterial(Material mat)
    {
        if (mat == null || mat.shader == null) return false;
        if (mat.renderQueue >= 2500) return false; // Não mexe em materiais transparentes/VFX

        string shaderName = mat.shader.name;
        if (shaderName == "Custom/DitherWall_URP") return false;

        return shaderName == "Universal Render Pipeline/Lit" ||
               shaderName == "Universal Render Pipeline/Simple Lit" ||
               shaderName == "Standard" ||
               shaderName == "Autodesk Interactive";
    }

    private Material GetOrCreateDitherMaterial(Material src, Shader ditherShader)
    {
        if (runtimeDitherMaterialCache.TryGetValue(src, out Material cached) && cached != null)
        {
            return cached;
        }

        Material dst = new Material(ditherShader);
        dst.name = src.name + "_DungeonDither";

        // Base map & color
        if (src.HasProperty("_BaseMap") && src.GetTexture("_BaseMap") != null)
        {
            dst.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
            dst.SetTextureScale("_BaseMap", src.GetTextureScale("_BaseMap"));
            dst.SetTextureOffset("_BaseMap", src.GetTextureOffset("_BaseMap"));
        }
        else if (src.HasProperty("_MainTex") && src.GetTexture("_MainTex") != null)
        {
            dst.SetTexture("_BaseMap", src.GetTexture("_MainTex"));
            dst.SetTextureScale("_BaseMap", src.GetTextureScale("_MainTex"));
            dst.SetTextureOffset("_BaseMap", src.GetTextureOffset("_MainTex"));
        }

        if (src.HasProperty("_BaseColor"))
            dst.SetColor("_BaseColor", src.GetColor("_BaseColor"));
        else if (src.HasProperty("_Color"))
            dst.SetColor("_BaseColor", src.GetColor("_Color"));

        // Normal map
        if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null)
        {
            dst.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
            dst.SetFloat("_EnableNormalMap", 1f);
            dst.EnableKeyword("_NORMALMAP");
            if (src.HasProperty("_BumpScale"))
                dst.SetFloat("_BumpScale", src.GetFloat("_BumpScale"));
        }

        // Metallic / Smoothness
        if (src.HasProperty("_MetallicGlossMap") && src.GetTexture("_MetallicGlossMap") != null)
        {
            dst.SetTexture("_MetallicGlossMap", src.GetTexture("_MetallicGlossMap"));
            dst.SetFloat("_EnableMetallicMap", 1f);
            dst.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        if (src.HasProperty("_Metallic"))
            dst.SetFloat("_Metallic", src.GetFloat("_Metallic"));
        if (src.HasProperty("_Smoothness"))
            dst.SetFloat("_Smoothness", src.GetFloat("_Smoothness"));
        else if (src.HasProperty("_Glossiness"))
            dst.SetFloat("_Smoothness", src.GetFloat("_Glossiness"));

        // Occlusion
        if (src.HasProperty("_OcclusionMap") && src.GetTexture("_OcclusionMap") != null)
        {
            dst.SetTexture("_OcclusionMap", src.GetTexture("_OcclusionMap"));
            dst.SetFloat("_EnableOcclusionMap", 1f);
            dst.EnableKeyword("_OCCLUSIONMAP");
            if (src.HasProperty("_OcclusionStrength"))
                dst.SetFloat("_OcclusionStrength", src.GetFloat("_OcclusionStrength"));
        }

        // Emission
        if (src.IsKeywordEnabled("_EMISSION"))
        {
            dst.SetFloat("_EnableEmission", 1f);
            dst.EnableKeyword("_EMISSION");
            if (src.HasProperty("_EmissionColor"))
                dst.SetColor("_EmissionColor", src.GetColor("_EmissionColor"));
            if (src.HasProperty("_EmissionMap") && src.GetTexture("_EmissionMap") != null)
                dst.SetTexture("_EmissionMap", src.GetTexture("_EmissionMap"));
        }

        // Parâmetros de Dither Wall Fade (calibrados para nunca furar o chão, apenas paredes altas bloqueando a visão)
        dst.SetFloat("_EnableDitherFade", 1f);
        dst.SetFloat("_FadeNearDistance", dungeonDitherNearDistance);
        dst.SetFloat("_FadeFarDistance", dungeonDitherFarDistance);
        dst.SetFloat("_FadeOffsetY", 1.5f);
        dst.SetFloat("_VerticalDistanceWeight", 0.25f);
        dst.SetFloat("_MinDitherAlpha", 0f);
        dst.SetFloat("_DitherDotSize", dungeonDitherDotSize);
        dst.SetFloat("_DitherPattern", 0f);
        dst.SetFloat("_EnablePlayerFade", 1f);
        dst.SetFloat("_PlayerFadeRadius", dungeonDitherPlayerRadius);
        dst.SetFloat("_PlayerFadeFeather", dungeonDitherPlayerFeather);
        dst.SetFloat("_PlayerYOffset", dungeonDitherPlayerYOffset);

        runtimeDitherMaterialCache[src] = dst;
        return dst;
    }

    /// <summary>
    /// Calcula os bounds combinados de todas as fontes de geometria do NavMesh.
    /// </summary>
    Bounds CalculateNavMeshBounds(List<NavMeshBuildSource> sources)
    {
        Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool initialized = false;

        foreach (var src in sources)
        {
            Bounds srcBounds;

            if (src.shape == NavMeshBuildSourceShape.Mesh && src.sourceObject is Mesh mesh)
            {
                // Transforma os bounds locais do mesh para world space via Matrix4x4
                srcBounds = TransformBounds(src.transform, mesh.bounds);
            }
            else
            {
                // Box, Sphere, Capsule — transforma tamanho e posição corretamente via matrix
                srcBounds = TransformBounds(src.transform, new Bounds(Vector3.zero, src.size));
            }

            if (!initialized)
            {
                bounds = srcBounds;
                initialized = true;
            }
            else
            {
                bounds.Encapsulate(srcBounds);
            }
        }

        // Margem extra para evitar cortar bordas
        bounds.Expand(2f);
        return bounds;
    }

    /// <summary>
    /// Transforma Bounds locais para world space usando uma Matrix4x4.
    /// Lida corretamente com rotação e escala não-uniforme.
    /// </summary>
    static Bounds TransformBounds(Matrix4x4 matrix, Bounds localBounds)
    {
        Vector3 center = matrix.MultiplyPoint3x4(localBounds.center);

        // Extrai os eixos escalados da matrix para calcular o tamanho correto
        Vector3 extents = localBounds.extents;
        Vector3 axisX = new Vector3(matrix.m00, matrix.m10, matrix.m20) * extents.x;
        Vector3 axisY = new Vector3(matrix.m01, matrix.m11, matrix.m21) * extents.y;
        Vector3 axisZ = new Vector3(matrix.m02, matrix.m12, matrix.m22) * extents.z;

        // O tamanho no world space é a soma dos valores absolutos dos eixos transformados
        float worldExtentX = Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x);
        float worldExtentY = Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y);
        float worldExtentZ = Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z);

        return new Bounds(center, new Vector3(worldExtentX, worldExtentY, worldExtentZ) * 2f);
    }
}
