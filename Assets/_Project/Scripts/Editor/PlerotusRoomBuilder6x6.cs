using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Ferramenta de Level Design Modular 6m x 6m para Leaving Plerotus.
/// Menu: Tools -> Plerotus -> Montador de Salas 6x6
///
/// Recursos:
///   1. Gera e aplica automaticamente o Shader URP World-Space + Materiais Mestres nos 11 FBX.
///   2. Pintura interativa na Scene View com Snap exato de 6m, rotação 90° (tecla R) e preview das setas de conexão.
///   3. Botão "Preencher Anti-Void" que cerca a sala com anéis de Tile_00_Paredao_Cheio (zero sobreposição / zero Z-fighting).
///   4. Botão "Finalizar Colliders" que cria chão plano limpo (Layer Ground) e barreiras sólidas nas paredes.
///   5. Botão "Gerar Sala Piloto 6x6" pra testar escala, câmera e anti-void na hora!
/// </summary>
public class PlerotusRoomBuilder6x6 : EditorWindow
{
    private const string KIT_ROOT = "Assets/_Project/Enviroment/Map/KitModular_6x6";
    private const string FBX_FOLDER = KIT_ROOT + "/FBX";
    private const string MAT_FOLDER = KIT_ROOT + "/Materials";
    private const string ROOMS_PREFAB_FOLDER = KIT_ROOT + "/Rooms";
    private const string BARRIER_PREFAB_PATH = "Assets/_Project/Enviroment/Map/New map/BossRoom/Barreira.prefab";
    private const string SHADER_NAME = "Plerotus/BiomeModular_URP";
    private const float TILE_SIZE = 6.0f;
    private const float FLOOR_THICKNESS = 0.80f;
    private const float WALL_BLOCKER_HEIGHT = 4.5f;

    private enum ToolMode { PintarBloco, ColocarEntrada, ColocarSaida }

    private struct TileEntry
    {
        public string key;
        public string fbxName;
        public string label;
        public string hint;
    }

    private static readonly TileEntry[] TILE_CATALOG = new[]
    {
        new TileEntry { key = "SOLID_WALL",     fbxName = "Tile_00_Paredao_Cheio",   label = "00 • Paredão Cheio",   hint = "Anti-Void (fechado)" },
        new TileEntry { key = "CENTER",         fbxName = "Tile_01_Centro_Plano",    label = "01 • Centro Plano",    hint = "4 lados abertos" },
        new TileEntry { key = "EDGE",           fbxName = "Tile_02_Borda_Reta",      label = "02 • Borda Reta",      hint = "3 abertos + 1 parede" },
        new TileEntry { key = "CORNER_SQ",      fbxName = "Tile_03_Canto_Quadrado",  label = "03 • Canto Quadrado",  hint = "2 abertos + quina 90°" },
        new TileEntry { key = "CORNER_ROUND",   fbxName = "Tile_04_Canto_Circular",  label = "04 • Canto Circular",  hint = "2 abertos + curva 90°" },
        new TileEntry { key = "DIAGONAL",       fbxName = "Tile_05_Diagonal",        label = "05 • Diagonal 45°",    hint = "2 abertos + chanfro 45°" },
        new TileEntry { key = "INNER_CORNER",   fbxName = "Tile_06_Canto_Interno",   label = "06 • Canto Interno",   hint = "4 abertos + 1 quina" },
        new TileEntry { key = "CORRIDOR_MOUTH", fbxName = "Tile_06B_Boca_Corredor",  label = "06B • Boca Corredor",  hint = "Entrada corredor 6m" },
        new TileEntry { key = "CORRIDOR",       fbxName = "Tile_07_Corredor",        label = "07 • Corredor 6m",     hint = "2 paredes opostas" },
        new TileEntry { key = "DEAD_END",       fbxName = "Tile_08_Beco_DeadEnd",    label = "08 • Beco DeadEnd",    hint = "3 paredes + 1 entrada" },
        new TileEntry { key = "CORRIDOR_TURN",  fbxName = "Tile_09_Curva_Corredor",  label = "09 • Curva Corredor",  hint = "Curva 90° de 1 bloco" },
    };

    // Estado da janela
    private Transform activeRoomRoot;
    private int selectedTileIndex = 1; // Centro Plano
    private int rotationSteps = 0;     // 0, 1, 2, 3 (* 90 graus em Y)
    private bool paintMode = false;
    private ToolMode currentToolMode = ToolMode.PintarBloco;
    private int antiVoidRings = 2;
    private Vector2 scrollPos;

    // Cache de prefabs FBX e lados abertos detectados diretamente na malha importada
    private readonly Dictionary<string, GameObject> loadedTiles = new Dictionary<string, GameObject>();
    private readonly Dictionary<string, bool[]> openSidesCache = new Dictionary<string, bool[]>(); // [N(+Z), E(+X), S(-Z), W(-X)]
    private Vector2Int hoverCell;
    private bool hasHoverCell;

    [MenuItem("Tools/Plerotus/Montador de Salas 6x6")]
    public static void OpenWindow()
    {
        var win = GetWindow<PlerotusRoomBuilder6x6>("Montador 6x6");
        win.minSize = new Vector2(340f, 520f);
        win.Show();
    }

    private void OnEnable()
    {
        RefreshTileCache();
        SceneView.duringSceneGui += OnSceneGUI;
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
    }

    private void RefreshTileCache()
    {
        loadedTiles.Clear();
        openSidesCache.Clear();
        foreach (var entry in TILE_CATALOG)
        {
            string path = $"{FBX_FOLDER}/{entry.fbxName}.fbx";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
            {
                loadedTiles[entry.key] = prefab;
                openSidesCache[entry.key] = DetectOpenSidesFromPrefab(prefab);
            }
        }
    }

    /// <summary>
    /// Auto-calibra quais lados [0=N(+Z), 1=E(+X), 2=S(-Z), 3=W(-X)] são abertos (piso Y~0)
    /// lendo diretamente os vértices importados pela Unity — impossível ficar espelhado!
    /// </summary>
    private static bool[] DetectOpenSidesFromPrefab(GameObject prefab)
    {
        bool[] open = new bool[4]; // N, E, S, W
        MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return open;

        Vector3[] verts = mf.sharedMesh.vertices;
        Transform t = mf.transform;
        Matrix4x4 mat = prefab.transform.worldToLocalMatrix * t.localToWorldMatrix;

        float[] maxYAtMid = { -99f, -99f, -99f, -99f };
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p = mat.MultiplyPoint3x4(verts[i]);
            if (p.y < -0.25f) continue; // Ignora fundo sólido (Z=-0.80)

            // Norte (+Z ~ +3, X ~ 0)
            if (p.z > 2.75f && Mathf.Abs(p.x) < 0.45f) maxYAtMid[0] = Mathf.Max(maxYAtMid[0], p.y);
            // Leste (+X ~ +3, Z ~ 0)
            if (p.x > 2.75f && Mathf.Abs(p.z) < 0.45f) maxYAtMid[1] = Mathf.Max(maxYAtMid[1], p.y);
            // Sul (-Z ~ -3, X ~ 0)
            if (p.z < -2.75f && Mathf.Abs(p.x) < 0.45f) maxYAtMid[2] = Mathf.Max(maxYAtMid[2], p.y);
            // Oeste (-X ~ -3, Z ~ 0)
            if (p.x < -2.75f && Mathf.Abs(p.z) < 0.45f) maxYAtMid[3] = Mathf.Max(maxYAtMid[3], p.y);
        }

        for (int s = 0; s < 4; s++)
            open[s] = maxYAtMid[s] > -10f && maxYAtMid[s] < 0.25f;

        return open;
    }

    /// <summary>
    /// Encontra a rotação Y (0, 90, 180, 270) que faz um tile ter exatamente o padrão desejado de lados abertos [N,E,S,W].
    /// </summary>
    private int FindRotationForOpenMask(string tileKey, bool needN, bool needE, bool needS, bool needW)
    {
        if (!openSidesCache.TryGetValue(tileKey, out bool[] baseOpen)) return 0;
        bool[] target = { needN, needE, needS, needW };
        for (int rot = 0; rot < 4; rot++)
        {
            bool match = true;
            for (int s = 0; s < 4; s++)
            {
                // Rotação horária de +90° em Y na Unity: N(0)->E(1)->S(2)->W(3)
                int srcSide = (s - rot + 4) % 4;
                if (baseOpen[srcSide] != target[s])
                {
                    match = false;
                    break;
                }
            }
            if (match) return rot;
        }
        return 0;
    }

    /// <summary>
    /// Para tiles com 4 lados abertos mas quina(s) interna(s) (INNER_CORNER / CORRIDOR_MOUTH),
    /// detecta os vértices elevados (>0.45m) nos 4 cantos [NE, SE, SW, NW] e encontra a rotação exata!
    /// </summary>
    private int FindRotationForCornerPosts(string tileKey, bool postNE, bool postSE, bool postSW, bool postNW)
    {
        if (!loadedTiles.TryGetValue(tileKey, out GameObject prefab)) return 0;
        MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return 0;

        Vector3[] verts = mf.sharedMesh.vertices;
        Matrix4x4 mat = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
        bool[] basePosts = new bool[4]; // 0=NE(+X,+Z), 1=SE(+X,-Z), 2=SW(-X,-Z), 3=NW(-X,+Z)

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p = mat.MultiplyPoint3x4(verts[i]);
            if (p.y < 0.45f) continue;
            if (p.x > 2.6f && p.z > 2.6f) basePosts[0] = true;
            if (p.x > 2.6f && p.z < -2.6f) basePosts[1] = true;
            if (p.x < -2.6f && p.z < -2.6f) basePosts[2] = true;
            if (p.x < -2.6f && p.z > 2.6f) basePosts[3] = true;
        }

        bool[] target = { postNE, postSE, postSW, postNW };
        for (int rot = 0; rot < 4; rot++)
        {
            bool match = true;
            for (int c = 0; c < 4; c++)
            {
                int srcC = (c - rot + 4) % 4;
                if (basePosts[srcC] != target[c])
                {
                    match = false;
                    break;
                }
            }
            if (match) return rot;
        }
        return 0;
    }

    private void OnGUI()
    {
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

        EditorGUILayout.LabelField("Kit Modular 6m × 6m — Leaving Plerotus", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            $"Blocos carregados: {loadedTiles.Count}/{TILE_CATALOG.Length}\n" +
            "Fluxo rápido: 1) Aplicar Materiais Mestres  2) Gerar Sala Piloto ou Pintar Blocos  3) Preencher Anti-Void + Finalizar Colliders.",
            loadedTiles.Count == TILE_CATALOG.Length ? MessageType.Info : MessageType.Warning);

        if (loadedTiles.Count < TILE_CATALOG.Length)
        {
            if (GUILayout.Button("Recarregar FBX da Pasta KitModular_6x6/FBX"))
                RefreshTileCache();
        }

        EditorGUILayout.Space(6);

        // --- SEÇÃO 1: MATERIAIS MESTRES ---
        EditorGUILayout.LabelField("1. Materiais Mestres & Shader URP", EditorStyles.boldLabel);
        if (GUILayout.Button("Criar & Aplicar Materiais Mestres nos 11 FBX", GUILayout.Height(28)))
        {
            SetupAndApplyMasterMaterials();
        }

        EditorGUILayout.Space(8);

        // --- SEÇÃO 2: SALA ATIVA ---
        EditorGUILayout.LabelField("2. Sala Ativa na Cena", EditorStyles.boldLabel);
        activeRoomRoot = (Transform)EditorGUILayout.ObjectField("Raiz da Sala", activeRoomRoot, typeof(Transform), true);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Nova Sala Vazia"))
        {
            CreateEmptyRoom("Room_Modular_6x6");
        }
        if (GUILayout.Button("Gerar Sala Piloto"))
        {
            GeneratePilotRoom();
        }
        if (GUILayout.Button("Gerar Corredor 1×3"))
        {
            GenerateTransitionCorridor1x3();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(8);

        // --- SEÇÃO 3: PINTURA INTERATIVA E PORTAS ---
        EditorGUILayout.LabelField("3. Ferramentas na Scene View (Grid 6m)", EditorStyles.boldLabel);
        Color prevBg = GUI.backgroundColor;
        GUI.backgroundColor = paintMode ? new Color(0.25f, 0.85f, 0.55f) : prevBg;
        if (GUILayout.Button(paintMode ? "● SCENE VIEW ATIVA (Clique p/ Desligar)" : "Ativar Ferramenta na Scene View", GUILayout.Height(30)))
        {
            paintMode = !paintMode;
            if (paintMode && activeRoomRoot == null)
                CreateEmptyRoom("Room_Modular_6x6");
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = prevBg;

        EditorGUILayout.BeginHorizontal();
        GUI.backgroundColor = currentToolMode == ToolMode.PintarBloco ? new Color(0.35f, 0.72f, 1f) : prevBg;
        if (GUILayout.Button("Pintar Blocos")) { currentToolMode = ToolMode.PintarBloco; paintMode = true; SceneView.RepaintAll(); }
        GUI.backgroundColor = currentToolMode == ToolMode.ColocarEntrada ? new Color(0.15f, 0.85f, 1f) : prevBg;
        if (GUILayout.Button("+ Porta Entrada")) { currentToolMode = ToolMode.ColocarEntrada; paintMode = true; SceneView.RepaintAll(); }
        GUI.backgroundColor = currentToolMode == ToolMode.ColocarSaida ? new Color(1f, 0.65f, 0.2f) : prevBg;
        if (GUILayout.Button("+ Porta Saída")) { currentToolMode = ToolMode.ColocarSaida; paintMode = true; SceneView.RepaintAll(); }
        GUI.backgroundColor = prevBg;
        EditorGUILayout.EndHorizontal();

        if (paintMode)
        {
            string help = currentToolMode == ToolMode.PintarBloco
                ? "Pintar Blocos:\n• Clique Esquerdo: Colocar / Substituir bloco\n• Shift + Clique Esquerdo: Apagar bloco\n• Tecla R: Girar 90°"
                : "Colocar Porta (Entrada/Saída):\n• Passe o mouse na célula da abertura e aperte R pra apontar pra FORA\n• Clique Esquerdo: Cria ConnectionPoint travado na borda 6m (doorWidth 5m) + Barreira!";
            EditorGUILayout.HelpBox(help, MessageType.None);
        }

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField($"Rotação Atual: {rotationSteps * 90}°", GUILayout.Width(140));
        if (GUILayout.Button("Girar -90°")) { rotationSteps = (rotationSteps + 3) % 4; SceneView.RepaintAll(); }
        if (GUILayout.Button("Girar +90° (R)")) { rotationSteps = (rotationSteps + 1) % 4; SceneView.RepaintAll(); }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(4);
        for (int i = 0; i < TILE_CATALOG.Length; i++)
        {
            var entry = TILE_CATALOG[i];
            bool selected = (i == selectedTileIndex);
            GUI.backgroundColor = selected ? new Color(0.35f, 0.72f, 1.0f) : prevBg;
            if (GUILayout.Button($"{entry.label}   ({entry.hint})", GUILayout.Height(24)))
            {
                selectedTileIndex = i;
                SceneView.RepaintAll();
            }
        }
        GUI.backgroundColor = prevBg;

        EditorGUILayout.Space(10);

        // --- SEÇÃO 4: ANTI-VOID E COLLIDERS ---
        EditorGUILayout.LabelField("4. Anti-Void & Finalização (NavMesh)", EditorStyles.boldLabel);
        antiVoidRings = EditorGUILayout.IntSlider("Anéis Anti-Void (×6m)", antiVoidRings, 1, 4);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button($"Preencher Anti-Void ({antiVoidRings * 6}m)", GUILayout.Height(28)))
        {
            if (activeRoomRoot != null) FillAntiVoidAroundRoom(activeRoomRoot, antiVoidRings);
            else EditorUtility.DisplayDialog("Montador 6x6", "Selecione ou crie uma Sala primeiro.", "OK");
        }
        if (GUILayout.Button("Limpar Anti-Void", GUILayout.Height(28), GUILayout.Width(120)))
        {
            if (activeRoomRoot != null) ClearChildContainer(activeRoomRoot, "AntiVoid");
        }
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Gerar Colliders Limpos (Ground + Paredes)", GUILayout.Height(28)))
        {
            if (activeRoomRoot != null) RebuildCleanColliders(activeRoomRoot);
            else EditorUtility.DisplayDialog("Montador 6x6", "Selecione ou crie uma Sala primeiro.", "OK");
        }

        if (GUILayout.Button("Gerar Trigger de Combate + SpawnArea (Trava Barreiras)", GUILayout.Height(28)))
        {
            if (activeRoomRoot != null) RebuildCombatTriggerAndSpawnArea(activeRoomRoot);
            else EditorUtility.DisplayDialog("Montador 6x6", "Selecione ou crie uma Sala primeiro.", "OK");
        }

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("5. Exportar Prefab p/ LevelGenerator", EditorStyles.boldLabel);
        GUI.backgroundColor = new Color(0.35f, 0.88f, 0.50f);
        if (GUILayout.Button("Salvar Sala como Prefab (Sem Anti-Void Local)", GUILayout.Height(32)))
        {
            if (activeRoomRoot != null) SaveRoomAsPrefabClean(activeRoomRoot);
            else EditorUtility.DisplayDialog("Montador 6x6", "Selecione ou crie uma Sala primeiro.", "OK");
        }
        GUI.backgroundColor = prevBg;

        EditorGUILayout.EndScrollView();
    }

    // =========================================================================
    // MATERIAIS MESTRES (Shader Plerotus/BiomeModular_URP + Remap nos 11 FBX)
    // =========================================================================
    private void SetupAndApplyMasterMaterials()
    {
        Shader biomeShader = Shader.Find(SHADER_NAME);
        if (biomeShader == null)
        {
            EditorUtility.DisplayDialog("Shader não encontrado",
                $"Não encontrei o shader '{SHADER_NAME}'. Aguarde a Unity terminar de compilar os shaders e tente novamente.", "OK");
            return;
        }

        if (!AssetDatabase.IsValidFolder(MAT_FOLDER))
        {
            Directory.CreateDirectory(MAT_FOLDER);
            AssetDatabase.Refresh();
        }

        // 1) Materiais dos blocos base (Piso, Parede, Lateral)
        Material mPiso = CreateOrUpdateBiomeMaterial(
            $"{MAT_FOLDER}/M_Biome6x6_Piso.mat", biomeShader,
            baseColor: new Color(0.32f, 0.29f, 0.47f, 1f),
            macroColor: new Color(0.22f, 0.20f, 0.36f, 1f),
            wallColor: new Color(0.21f, 0.19f, 0.34f, 1f),
            bevelColor: new Color(0.42f, 0.38f, 0.58f, 1f),
            macroScale: 14f, macroStrength: 0.45f, smoothness: 0.18f, heightTint: true);

        Material mParede = CreateOrUpdateBiomeMaterial(
            $"{MAT_FOLDER}/M_Biome6x6_Parede.mat", biomeShader,
            baseColor: new Color(0.24f, 0.21f, 0.38f, 1f),
            macroColor: new Color(0.15f, 0.13f, 0.26f, 1f),
            wallColor: new Color(0.20f, 0.18f, 0.33f, 1f),
            bevelColor: new Color(0.41f, 0.37f, 0.57f, 1f),
            macroScale: 16f, macroStrength: 0.50f, smoothness: 0.16f, heightTint: true);

        Material mLateral = CreateOrUpdateBiomeMaterial(
            $"{MAT_FOLDER}/M_Biome6x6_Lateral.mat", biomeShader,
            baseColor: new Color(0.10f, 0.09f, 0.18f, 1f),
            macroColor: new Color(0.06f, 0.05f, 0.12f, 1f),
            wallColor: new Color(0.10f, 0.09f, 0.18f, 1f),
            bevelColor: new Color(0.14f, 0.12f, 0.24f, 1f),
            macroScale: 12f, macroStrength: 0.30f, smoothness: 0.08f, heightTint: false);

        // 2) Materiais iniciais para as 5 Decorações (seguindo exatamente a paleta do conceito!)
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? biomeShader;
        CreateStarterDecoMaterial($"{MAT_FOLDER}/M_Deco_RaizesCinzas.mat",     urpLit, new Color(0.22f, 0.21f, 0.24f, 1f), 0.12f, Color.black);
        CreateStarterDecoMaterial($"{MAT_FOLDER}/M_Deco_CristalRosa.mat",      urpLit, new Color(0.86f, 0.26f, 0.78f, 1f), 0.72f, new Color(0.65f, 0.12f, 0.58f, 1f));
        CreateStarterDecoMaterial($"{MAT_FOLDER}/M_Deco_Pedra.mat",            biomeShader, new Color(0.27f, 0.25f, 0.42f, 1f), 0.15f, Color.black);
        CreateStarterDecoMaterial($"{MAT_FOLDER}/M_Deco_MusgoDesaturado.mat",  urpLit, new Color(0.28f, 0.35f, 0.24f, 1f), 0.10f, Color.black);
        CreateStarterDecoMaterial($"{MAT_FOLDER}/M_Deco_PlantasAlien.mat",     urpLit, new Color(0.82f, 0.56f, 0.24f, 1f), 0.25f, Color.black);

        AssetDatabase.SaveAssets();

        // 3) Remapeia os 3 materiais do Blender nos 11 FBX
        int remappedCount = 0;
        foreach (var entry in TILE_CATALOG)
        {
            string fbxPath = $"{FBX_FOLDER}/{entry.fbxName}.fbx";
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null) continue;

            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_Piso_Base"), mPiso);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_Parede_Base"), mParede);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_Bloco_Lateral"), mLateral);
            importer.SaveAndReimport();
            remappedCount++;
        }

        RefreshTileCache();
        Debug.Log($"[Montador 6x6] Materiais Mestres URP criados e aplicados em {remappedCount} blocos FBX em '{MAT_FOLDER}'.");
    }

    private static Material CreateOrUpdateBiomeMaterial(
        string path, Shader shader, Color baseColor, Color macroColor, Color wallColor, Color bevelColor,
        float macroScale, float macroStrength, float smoothness, bool heightTint)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetColor("_MacroColor", macroColor);
        mat.SetColor("_WallColor", wallColor);
        mat.SetColor("_BevelColor", bevelColor);
        mat.SetFloat("_UseWorldUV", 1f);
        mat.SetFloat("_WorldUVScale", TILE_SIZE);
        mat.SetFloat("_MacroScale", macroScale);
        mat.SetFloat("_MacroStrength", macroStrength);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_EnableHeightTint", heightTint ? 1f : 0f);
        mat.SetFloat("_HeightMin", 0.04f);
        mat.SetFloat("_HeightMax", 0.85f);
        mat.SetFloat("_BevelHighlight", 0.45f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void CreateStarterDecoMaterial(string path, Shader shader, Color color, float smoothness, Color emission)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        if (emission.maxColorComponent > 0.01f)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
        }
        AssetDatabase.CreateAsset(mat, path);
    }

    // =========================================================================
    // PINTURA INTERATIVA NA SCENE VIEW (SNAP 6M + TECLA R)
    // =========================================================================
    private void OnSceneGUI(SceneView sceneView)
    {
        if (!paintMode || activeRoomRoot == null) return;
        Event e = Event.current;
        if (e == null) return;

        // Tecla R gira 90 graus
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.R)
        {
            rotationSteps = (rotationSteps + 1) % 4;
            e.Use();
            Repaint();
            sceneView.Repaint();
            return;
        }

        // Raycast no plano do chão da sala (Y = activeRoomRoot.position.y)
        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        Plane floorPlane = new Plane(Vector3.up, activeRoomRoot.position);
        if (floorPlane.Raycast(ray, out float enter))
        {
            Vector3 hitWorld = ray.GetPoint(enter);
            Vector3 local = hitWorld - activeRoomRoot.position;
            hoverCell = new Vector2Int(
                Mathf.RoundToInt(local.x / TILE_SIZE),
                Mathf.RoundToInt(local.z / TILE_SIZE));
            hasHoverCell = true;
        }
        else
        {
            hasHoverCell = false;
        }

        if (!hasHoverCell) return;

        DrawGhostGizmo(hoverCell);

        // Captura clique esquerdo para pintar/apagar (sem bloquear Alt+Click da câmera)
        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(controlId);
        }
        else if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
        {
            if (currentToolMode == ToolMode.PintarBloco)
            {
                if (e.shift)
                    EraseTileAtCell(activeRoomRoot, hoverCell);
                else
                    PlaceTileAtCell(activeRoomRoot, hoverCell, TILE_CATALOG[selectedTileIndex].key, rotationSteps);
            }
            else
            {
                ConnectionPoint.PointType pt = (currentToolMode == ToolMode.ColocarEntrada)
                    ? ConnectionPoint.PointType.Entrada
                    : ConnectionPoint.PointType.Saida;
                PlaceDoorwayAndBarrier(activeRoomRoot, hoverCell, rotationSteps, pt);
            }

            e.Use();
        }

        if (e.type == EventType.MouseMove)
            sceneView.Repaint();
    }

    private void DrawGhostGizmo(Vector2Int cell)
    {
        Vector3 center = activeRoomRoot.position + new Vector3(cell.x * TILE_SIZE, 0.04f, cell.y * TILE_SIZE);
        Vector3[] dirs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };

        if (currentToolMode != ToolMode.PintarBloco)
        {
            bool isEntrada = currentToolMode == ToolMode.ColocarEntrada;
            Vector3 dir = dirs[rotationSteps % 4];
            Vector3 edgePos = center + dir * (TILE_SIZE * 0.5f);

            Handles.color = isEntrada ? new Color(0.05f, 0.9f, 1f, 0.95f) : new Color(1f, 0.6f, 0.1f, 0.95f);
            Handles.DrawWireCube(center, new Vector3(TILE_SIZE, 0.06f, TILE_SIZE));
            Handles.DrawLine(edgePos, edgePos + dir * 2.0f);
            Handles.ConeHandleCap(0, edgePos + dir * 2.0f, Quaternion.LookRotation(dir), 0.65f, EventType.Repaint);
            Handles.Label(edgePos + Vector3.up * 0.8f, $"{(isEntrada ? "PORTA ENTRADA" : "PORTA SAÍDA")} (5m)\nApontando {rotationSteps * 90}° [R gira]");
            return;
        }

        var entry = TILE_CATALOG[selectedTileIndex];

        Handles.color = Event.current.shift ? new Color(1f, 0.25f, 0.25f, 0.9f) : new Color(0.1f, 0.9f, 1f, 0.95f);
        Handles.DrawWireCube(center, new Vector3(TILE_SIZE, 0.08f, TILE_SIZE));

        // Desenha setinhas ciano nos lados abertos da peça selecionada + rotação atual
        if (!Event.current.shift && openSidesCache.TryGetValue(entry.key, out bool[] baseOpen))
        {
            for (int s = 0; s < 4; s++)
            {
                int srcSide = (s - rotationSteps + 4) % 4;
                if (!baseOpen[srcSide]) continue;
                Vector3 dir = dirs[s];
                Vector3 edgeMid = center + dir * (TILE_SIZE * 0.5f - 0.15f);
                Handles.DrawLine(edgeMid - dir * 0.85f, edgeMid);
                Handles.ConeHandleCap(0, edgeMid - dir * 0.15f, Quaternion.LookRotation(dir), 0.45f, EventType.Repaint);
            }
        }

        Handles.Label(center + Vector3.up * 0.4f, $"{entry.label} [{rotationSteps * 90}°]\n({cell.x}, {cell.y})");
    }

    // =========================================================================
    // CRIAÇÃO / EDIÇÃO DE SALAS E SALA PILOTO PRONTA
    // =========================================================================
    private Transform CreateEmptyRoom(string roomName)
    {
        GameObject root = new GameObject(roomName);
        Undo.RegisterCreatedObjectUndo(root, "Criar Sala 6x6");
        GetOrCreateChild(root.transform, "Tiles");
        GetOrCreateChild(root.transform, "AntiVoid");
        GetOrCreateChild(root.transform, "Colliders");
        GetOrCreateChild(root.transform, "Decoracoes");

        RoomController rc = root.AddComponent<RoomController>();
        rc.isSafeRoom = true;
        rc.roomCategory = RoomController.RoomCategory.SafeRoom;

        activeRoomRoot = root.transform;
        Selection.activeGameObject = root;
        return root.transform;
    }

    private void PlaceTileAtCell(Transform roomRoot, Vector2Int cell, string tileKey, int rotSteps, string containerName = "Tiles")
    {
        if (!loadedTiles.TryGetValue(tileKey, out GameObject prefab)) return;

        Transform container = GetOrCreateChild(roomRoot, containerName);
        string cellTag = $"Cell_{cell.x}_{cell.y}";

        // Substitui tile existente nesta célula
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            Transform ch = container.GetChild(i);
            if (ch.name.StartsWith(cellTag + "_"))
                Undo.DestroyObjectImmediate(ch.gameObject);
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, container);
        inst.name = $"{cellTag}_{tileKey}";
        inst.transform.localPosition = new Vector3(cell.x * TILE_SIZE, 0f, cell.y * TILE_SIZE);
        inst.transform.localRotation = Quaternion.Euler(0f, rotSteps * 90f, 0f);
        inst.transform.localScale = Vector3.one;
        GameObjectUtility.SetStaticEditorFlags(inst, StaticEditorFlags.BatchingStatic);
        Undo.RegisterCreatedObjectUndo(inst, "Colocar Bloco 6x6");
    }

    private void EraseTileAtCell(Transform roomRoot, Vector2Int cell)
    {
        Transform container = roomRoot.Find("Tiles");
        if (container == null) return;
        string cellTag = $"Cell_{cell.x}_{cell.y}_";
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            if (container.GetChild(i).name.StartsWith(cellTag))
                Undo.DestroyObjectImmediate(container.GetChild(i).gameObject);
        }
    }

    private void GeneratePilotRoom()
    {
        if (loadedTiles.Count < TILE_CATALOG.Length)
        {
            RefreshTileCache();
            if (loadedTiles.Count < TILE_CATALOG.Length)
            {
                EditorUtility.DisplayDialog("FBX faltando",
                    $"Não encontrei os 11 FBX em '{FBX_FOLDER}'. Exporte no Blender primeiro!", "OK");
                return;
            }
        }

        // Garante que os Materiais Mestres já estejam criados e aplicados
        if (AssetDatabase.LoadAssetAtPath<Material>($"{MAT_FOLDER}/M_Biome6x6_Piso.mat") == null)
            SetupAndApplyMasterMaterials();

        Transform root = CreateEmptyRoom("Room_Piloto_6x6");

        // Monta automaticamente usando auto-calibração dos lados abertos [N, E, S, W] — zero erro de orientação!
        // Corredor largo Norte (1,3) e (2,3)
        PlaceTileAtCell(root, new Vector2Int(1, 3), "EDGE", FindRotationForOpenMask("EDGE", true, true, true, false));
        PlaceTileAtCell(root, new Vector2Int(2, 3), "EDGE", FindRotationForOpenMask("EDGE", true, false, true, true));

        // Linha Norte da Arena (0..3, 2)
        PlaceTileAtCell(root, new Vector2Int(0, 2), "CORNER_ROUND", FindRotationForOpenMask("CORNER_ROUND", false, true, true, false));
        PlaceTileAtCell(root, new Vector2Int(1, 2), "INNER_CORNER", FindRotationForCornerPosts("INNER_CORNER", false, false, false, true));
        PlaceTileAtCell(root, new Vector2Int(2, 2), "INNER_CORNER", FindRotationForCornerPosts("INNER_CORNER", true, false, false, false));
        PlaceTileAtCell(root, new Vector2Int(3, 2), "DIAGONAL",     FindRotationForOpenMask("DIAGONAL", false, false, true, true));

        // Miolo da Arena + Braço Leste (Boca -> Corredor 6m -> Curva 90° -> Beco DeadEnd)
        PlaceTileAtCell(root, new Vector2Int(0, 1), "EDGE",           FindRotationForOpenMask("EDGE", true, true, true, false));
        PlaceTileAtCell(root, new Vector2Int(1, 1), "CENTER",         0);
        PlaceTileAtCell(root, new Vector2Int(2, 1), "CENTER",         1);
        PlaceTileAtCell(root, new Vector2Int(3, 1), "CORRIDOR_MOUTH", FindRotationForCornerPosts("CORRIDOR_MOUTH", true, true, false, false));
        PlaceTileAtCell(root, new Vector2Int(4, 1), "CORRIDOR",       FindRotationForOpenMask("CORRIDOR", false, true, false, true));
        PlaceTileAtCell(root, new Vector2Int(5, 1), "CORRIDOR_TURN",  FindRotationForOpenMask("CORRIDOR_TURN", false, false, true, true));

        // Linha Sul da Arena + DeadEnd
        PlaceTileAtCell(root, new Vector2Int(0, 0), "CORNER_SQ",    FindRotationForOpenMask("CORNER_SQ", true, true, false, false));
        PlaceTileAtCell(root, new Vector2Int(1, 0), "EDGE",         FindRotationForOpenMask("EDGE", true, true, false, true));
        PlaceTileAtCell(root, new Vector2Int(2, 0), "EDGE",         FindRotationForOpenMask("EDGE", true, true, false, true));
        PlaceTileAtCell(root, new Vector2Int(3, 0), "CORNER_ROUND", FindRotationForOpenMask("CORNER_ROUND", true, false, false, true));
        PlaceTileAtCell(root, new Vector2Int(5, 0), "DEAD_END",     FindRotationForOpenMask("DEAD_END", true, false, false, false));

        // ConnectionPoint na entrada Norte
        GameObject cpObj = new GameObject("Connection_Entrada_Norte");
        cpObj.transform.SetParent(root, false);
        cpObj.transform.localPosition = new Vector3(1.5f * TILE_SIZE, 0f, 3.5f * TILE_SIZE);
        cpObj.transform.localRotation = Quaternion.identity;
        ConnectionPoint cp = cpObj.AddComponent<ConnectionPoint>();
        cp.pointType = ConnectionPoint.PointType.Entrada;
        cp.doorWidth = 10.0f;

        // Preenche automaticamente 2 anéis (12m) de Anti-Void sem tapar o portal Norte!
        FillAntiVoidAroundRoom(root, antiVoidRings);
        // Gera colliders limpos (Layer Ground + paredes invisíveis pra ninguém subir no platô)
        RebuildCleanColliders(root);

        Selection.activeGameObject = root.gameObject;
        SceneView.FrameLastActiveSceneView();
        Debug.Log("[Montador 6x6] Room_Piloto_6x6 gerada com Anti-Void (12m) e Colliders limpos!");
    }

    private void GenerateTransitionCorridor1x3()
    {
        if (loadedTiles.Count < TILE_CATALOG.Length) RefreshTileCache();
        if (!loadedTiles.ContainsKey("CORRIDOR"))
        {
            EditorUtility.DisplayDialog("FBX faltando", $"Não encontrei Tile_07_Corredor em '{FBX_FOLDER}'.", "OK");
            return;
        }
        if (AssetDatabase.LoadAssetAtPath<Material>($"{MAT_FOLDER}/M_Biome6x6_Piso.mat") == null)
            SetupAndApplyMasterMaterials();

        Transform root = CreateEmptyRoom("Transition_6x6_1x3");
        RoomController rc = root.GetComponent<RoomController>();
        if (rc != null)
        {
            rc.isSafeRoom = false;
            rc.roomCategory = RoomController.RoomCategory.Contemplation;
        }

        // Corredor horizontal de 3 blocos (18m de comprimento, 5m de vão livre) indo da Esquerda (-X) pra Direita (+X)
        int rotEW = FindRotationForOpenMask("CORRIDOR", false, true, false, true);
        PlaceTileAtCell(root, new Vector2Int(0, 0), "CORRIDOR", rotEW);
        PlaceTileAtCell(root, new Vector2Int(1, 0), "CORRIDOR", rotEW);
        PlaceTileAtCell(root, new Vector2Int(2, 0), "CORRIDOR", rotEW);

        // Entrada na Esquerda (-X -> rot 3) e Saída na Direita (+X -> rot 1)
        PlaceDoorwayAndBarrier(root, new Vector2Int(0, 0), 3, ConnectionPoint.PointType.Entrada, spawnBarrier: false);
        PlaceDoorwayAndBarrier(root, new Vector2Int(2, 0), 1, ConnectionPoint.PointType.Saida, spawnBarrier: false);

        RebuildCleanColliders(root);
        Selection.activeGameObject = root.gameObject;
        SceneView.FrameLastActiveSceneView();
        Debug.Log("[Montador 6x6] Corredor de Transição contínuo 1×3 (18m, Entrada -X -> Saída +X) criado!");
    }

    // =========================================================================
    // PORTAS (CONNECTIONPOINT 6M) + BARREIRAS + TRIGGER DE COMBATE + PREFAB
    // =========================================================================
    private void PlaceDoorwayAndBarrier(Transform roomRoot, Vector2Int cell, int dirSteps, ConnectionPoint.PointType pointType, bool spawnBarrier = true)
    {
        Vector3[] dirs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        Vector3 dir = dirs[dirSteps % 4];
        Vector3 localEdgePos = new Vector3(cell.x * TILE_SIZE, 0f, cell.y * TILE_SIZE) + dir * (TILE_SIZE * 0.5f);

        Transform doorsRoot = GetOrCreateChild(roomRoot, "Portas");
        string label = pointType == ConnectionPoint.PointType.Entrada ? "Entrada" : "Saida";
        GameObject cpObj = new GameObject($"CP_{label}_{cell.x}_{cell.y}");
        Undo.RegisterCreatedObjectUndo(cpObj, "Criar Porta 6x6");
        cpObj.transform.SetParent(doorsRoot, false);
        cpObj.transform.localPosition = localEdgePos;
        cpObj.transform.localRotation = Quaternion.LookRotation(dir);

        ConnectionPoint cp = cpObj.AddComponent<ConnectionPoint>();
        cp.pointType = pointType;
        cp.connectionTag = "Standard";
        cp.doorWidth = 5.0f;
        cp.doorHeight = 3.2f;
        cp.overlapDepth = 0.0f;

        if (!spawnBarrier) return;

        // Cria barreira de combate recuada 0.35m pra dentro da sala e registra em RoomController.doors[]
        GameObject barrierPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BARRIER_PREFAB_PATH);
        GameObject barrierInst;
        if (barrierPrefab != null)
        {
            barrierInst = (GameObject)PrefabUtility.InstantiatePrefab(barrierPrefab, doorsRoot);
            barrierInst.name = $"Barreira_{label}_{cell.x}_{cell.y}";
            barrierInst.transform.localPosition = localEdgePos - dir * 0.35f;
            barrierInst.transform.localRotation = Quaternion.LookRotation(dir);
            barrierInst.transform.localScale = new Vector3(0.45f, 1.0f, 1.0f);
        }
        else
        {
            barrierInst = new GameObject($"Barreira_{label}_{cell.x}_{cell.y}");
            barrierInst.transform.SetParent(doorsRoot, false);
            barrierInst.transform.localPosition = localEdgePos - dir * 0.35f;
            barrierInst.transform.localRotation = Quaternion.LookRotation(dir);
            BoxCollider bc = barrierInst.AddComponent<BoxCollider>();
            bc.size = new Vector3(5.2f, 3.5f, 0.5f);
            bc.center = new Vector3(0f, 1.75f, 0f);
            barrierInst.AddComponent<RoomBarrier>();
        }
        Undo.RegisterCreatedObjectUndo(barrierInst, "Criar Barreira 6x6");

        RoomController rc = roomRoot.GetComponent<RoomController>();
        if (rc != null)
        {
            List<GameObject> doorList = rc.doors != null ? new List<GameObject>(rc.doors) : new List<GameObject>();
            doorList.Add(barrierInst);
            Undo.RecordObject(rc, "Registrar Barreira no RoomController");
            rc.doors = doorList.ToArray();
            EditorUtility.SetDirty(rc);
        }
    }

    private void RebuildCombatTriggerAndSpawnArea(Transform roomRoot)
    {
        Transform tilesContainer = roomRoot.Find("Tiles");
        if (tilesContainer == null || tilesContainer.childCount == 0)
        {
            EditorUtility.DisplayDialog("Montador 6x6", "A sala ainda não tem blocos em 'Tiles'.", "OK");
            return;
        }

        // Calcula o retângulo interno jogável (recuado 1.8m das bordas/portas p/ não disparar no corredor)
        Vector3 min = new Vector3(float.MaxValue, 0f, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, 0f, float.MinValue);
        int count = 0;

        for (int i = 0; i < tilesContainer.childCount; i++)
        {
            Transform t = tilesContainer.GetChild(i);
            if (ExtractTileKey(t.name) == "SOLID_WALL") continue;
            Vector3 p = t.localPosition;
            min.x = Mathf.Min(min.x, p.x - TILE_SIZE * 0.5f);
            min.z = Mathf.Min(min.z, p.z - TILE_SIZE * 0.5f);
            max.x = Mathf.Max(max.x, p.x + TILE_SIZE * 0.5f);
            max.z = Mathf.Max(max.z, p.z + TILE_SIZE * 0.5f);
            count++;
        }

        if (count == 0) return;

        Transform existing = roomRoot.Find("SpawnArea_Combate");
        if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);

        const float inset = 1.8f;
        Vector3 size = new Vector3(
            Mathf.Max(3.0f, (max.x - min.x) - inset * 2f),
            4.0f,
            Mathf.Max(3.0f, (max.z - min.z) - inset * 2f));
        Vector3 center = new Vector3((min.x + max.x) * 0.5f, 2.0f, (min.z + max.z) * 0.5f);

        GameObject triggerObj = new GameObject("SpawnArea_Combate");
        Undo.RegisterCreatedObjectUndo(triggerObj, "Criar Trigger de Combate");
        triggerObj.transform.SetParent(roomRoot, false);
        triggerObj.transform.localPosition = center;

        BoxCollider box = triggerObj.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;

        RoomController rc = roomRoot.GetComponent<RoomController>() ?? roomRoot.gameObject.AddComponent<RoomController>();
        RoomTriggerProxy proxy = triggerObj.AddComponent<RoomTriggerProxy>();
        proxy.roomController = rc;

        Undo.RecordObject(rc, "Configurar RoomController de Combate");
        rc.isSafeRoom = false;
        rc.roomCategory = RoomController.RoomCategory.Combat;
        rc.spawnAreas = new List<BoxCollider> { box };
        EditorUtility.SetDirty(rc);

        Selection.activeGameObject = triggerObj;
        Debug.Log($"[Montador 6x6] SpawnArea_Combate criada ({size.x:F1}m × {size.z:F1}m) e vinculada ao RoomController + RoomTriggerProxy!");
    }

    private void SaveRoomAsPrefabClean(Transform roomRoot)
    {
        if (!AssetDatabase.IsValidFolder(ROOMS_PREFAB_FOLDER))
        {
            Directory.CreateDirectory(ROOMS_PREFAB_FOLDER);
            AssetDatabase.Refresh();
        }

        // Remove o AntiVoid local antes de salvar o Prefab (o LevelGenerator preenche o Anti-Void Global!)
        Transform antiVoid = roomRoot.Find("AntiVoid");
        bool hadAntiVoid = antiVoid != null && antiVoid.childCount > 0;
        if (hadAntiVoid)
            ClearChildContainer(roomRoot, "AntiVoid");

        string prefabPath = $"{ROOMS_PREFAB_FOLDER}/{roomRoot.name}.prefab";
        PrefabUtility.SaveAsPrefabAssetAndConnect(roomRoot.gameObject, prefabPath, InteractionMode.UserAction);

        if (hadAntiVoid)
            FillAntiVoidAroundRoom(roomRoot, antiVoidRings);

        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));
        Debug.Log($"[Montador 6x6] Prefab salvo limpo (sem Anti-Void local) em: {prefabPath}");
    }

    // =========================================================================
    // ANTI-VOID AUTOMÁTICO (ZERO SOBREPOSIÇÃO / ZERO Z-FIGHTING)
    // =========================================================================
    private void FillAntiVoidAroundRoom(Transform roomRoot, int rings)
    {
        if (!loadedTiles.TryGetValue("SOLID_WALL", out _))
        {
            RefreshTileCache();
            if (!loadedTiles.ContainsKey("SOLID_WALL")) return;
        }

        Transform tilesContainer = roomRoot.Find("Tiles");
        if (tilesContainer == null || tilesContainer.childCount == 0) return;

        ClearChildContainer(roomRoot, "AntiVoid");

        HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
        for (int i = 0; i < tilesContainer.childCount; i++)
        {
            Vector3 lp = tilesContainer.GetChild(i).localPosition;
            occupied.Add(new Vector2Int(Mathf.RoundToInt(lp.x / TILE_SIZE), Mathf.RoundToInt(lp.z / TILE_SIZE)));
        }

        // Mantém livres as células na frente de qualquer ConnectionPoint da sala
        HashSet<Vector2Int> portalClear = new HashSet<Vector2Int>();
        foreach (var cp in roomRoot.GetComponentsInChildren<ConnectionPoint>())
        {
            Vector3 localPos = roomRoot.InverseTransformPoint(cp.transform.position);
            Vector3 localFwd = roomRoot.InverseTransformDirection(cp.transform.forward).normalized;
            int halfWidthCells = Mathf.Max(0, Mathf.CeilToInt((cp.doorWidth * 0.5f) / TILE_SIZE) - 1);
            Vector3 localRight = new Vector3(localFwd.z, 0f, -localFwd.x);

            for (int step = 1; step <= rings + 1; step++)
            {
                for (int w = -halfWidthCells; w <= halfWidthCells; w++)
                {
                    Vector3 probe = localPos + localFwd * (step * TILE_SIZE * 0.5f) + localRight * (w * TILE_SIZE * 0.5f);
                    portalClear.Add(new Vector2Int(Mathf.RoundToInt(probe.x / TILE_SIZE), Mathf.RoundToInt(probe.z / TILE_SIZE)));
                }
            }
        }

        HashSet<Vector2Int> antiVoidCells = new HashSet<Vector2Int>();
        foreach (var c in occupied)
        {
            for (int dx = -rings; dx <= rings; dx++)
            {
                for (int dz = -rings; dz <= rings; dz++)
                {
                    var cand = new Vector2Int(c.x + dx, c.y + dz);
                    if (!occupied.Contains(cand) && !portalClear.Contains(cand))
                        antiVoidCells.Add(cand);
                }
            }
        }

        foreach (var c in antiVoidCells)
        {
            PlaceTileAtCell(roomRoot, c, "SOLID_WALL", 0, "AntiVoid");
        }

        Debug.Log($"[Montador 6x6] {antiVoidCells.Count} blocos Tile_00_Paredao_Cheio criados em '{roomRoot.name}/AntiVoid' ({rings * 6}m).");
    }

    // =========================================================================
    // COLLIDERS LIMPOS (PISO NA LAYER GROUND + BARREIRAS DE PAREDE)
    // =========================================================================
    private void RebuildCleanColliders(Transform roomRoot)
    {
        Transform tilesContainer = roomRoot.Find("Tiles");
        if (tilesContainer == null || tilesContainer.childCount == 0) return;

        ClearChildContainer(roomRoot, "Colliders");
        Transform colContainer = GetOrCreateChild(roomRoot, "Colliders");

        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer < 0) groundLayer = 0;

        Vector3[] dirs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };

        for (int i = 0; i < tilesContainer.childCount; i++)
        {
            Transform tile = tilesContainer.GetChild(i);
            string tileKey = ExtractTileKey(tile.name);
            if (tileKey == "SOLID_WALL") continue;

            // 1) Piso 100% plano na Layer Ground (zero catapulta / NavMesh limpo)
            GameObject floorColObj = new GameObject($"Floor_{tile.name}");
            floorColObj.layer = groundLayer;
            floorColObj.transform.SetParent(colContainer, false);
            floorColObj.transform.localPosition = tile.localPosition + new Vector3(0f, -FLOOR_THICKNESS * 0.5f, 0f);
            BoxCollider floorBox = floorColObj.AddComponent<BoxCollider>();
            floorBox.size = new Vector3(TILE_SIZE, FLOOR_THICKNESS, TILE_SIZE);
            GameObjectUtility.SetStaticEditorFlags(floorColObj, StaticEditorFlags.BatchingStatic);

            // 2) Barreiras verticais invisíveis nas bordas fechadas (impedem player/mobs de subir na parede de 0.85m)
            if (openSidesCache.TryGetValue(tileKey, out bool[] baseOpen))
            {
                int rotSteps = Mathf.RoundToInt(tile.localEulerAngles.y / 90f) % 4;
                if (rotSteps < 0) rotSteps += 4;

                if (tileKey == "DIAGONAL")
                {
                    // Barreira diagonal exata de 45° no lado fechado
                    int closedA = -1, closedB = -1;
                    for (int s = 0; s < 4; s++)
                    {
                        if (!baseOpen[(s - rotSteps + 4) % 4])
                        {
                            if (closedA < 0) closedA = s;
                            else closedB = s;
                        }
                    }
                    if (closedA >= 0 && closedB >= 0)
                    {
                        Vector3 diagNormal = (dirs[closedA] + dirs[closedB]).normalized;
                        GameObject diagWall = new GameObject($"WallDiag_{tile.name}");
                        diagWall.transform.SetParent(colContainer, false);
                        diagWall.transform.localPosition = tile.localPosition + diagNormal * 0.35f + Vector3.up * (WALL_BLOCKER_HEIGHT * 0.5f);
                        diagWall.transform.localRotation = Quaternion.LookRotation(diagNormal);
                        BoxCollider bw = diagWall.AddComponent<BoxCollider>();
                        bw.size = new Vector3(TILE_SIZE * 1.42f, WALL_BLOCKER_HEIGHT, 0.8f);
                    }
                }
                else
                {
                    for (int s = 0; s < 4; s++)
                    {
                        int srcSide = (s - rotSteps + 4) % 4;
                        if (baseOpen[srcSide]) continue;

                        Vector3 dir = dirs[s];
                        GameObject wallObj = new GameObject($"Wall_{s}_{tile.name}");
                        wallObj.transform.SetParent(colContainer, false);
                        // Posicionada logo na borda jogável (+2.75m)
                        wallObj.transform.localPosition = tile.localPosition + dir * (TILE_SIZE * 0.5f - 0.20f) + Vector3.up * (WALL_BLOCKER_HEIGHT * 0.5f);
                        wallObj.transform.localRotation = Quaternion.LookRotation(dir);
                        BoxCollider bw = wallObj.AddComponent<BoxCollider>();
                        bw.size = new Vector3(TILE_SIZE, WALL_BLOCKER_HEIGHT, 0.60f);
                    }
                }
            }
        }

        Debug.Log($"[Montador 6x6] Colliders limpos (Layer Ground + barreiras de parede) gerados em '{roomRoot.name}/Colliders'.");
    }

    private static string ExtractTileKey(string objName)
    {
        foreach (var entry in TILE_CATALOG)
        {
            if (objName.EndsWith("_" + entry.key, StringComparison.Ordinal))
                return entry.key;
        }
        return "CENTER";
    }

    private static Transform GetOrCreateChild(Transform parent, string childName)
    {
        Transform existing = parent.Find(childName);
        if (existing != null) return existing;
        GameObject go = new GameObject(childName);
        go.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(go, $"Criar {childName}");
        return go.transform;
    }

    private static void ClearChildContainer(Transform parent, string childName)
    {
        Transform container = parent.Find(childName);
        if (container == null) return;
        for (int i = container.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(container.GetChild(i).gameObject);
    }
}
