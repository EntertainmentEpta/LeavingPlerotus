using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Ferramenta leve de Lego 6m x 6m para Leaving Plerotus.
/// Menu: Tools -> Plerotus -> Lego 6x6 (Montar Salas na Mão)
///
/// Recursos:
///   1. Extrai apenas os 11 blocos necessários de KitModularnovomapa.fbx em 11 Prefabs limpos (pivô 0,0,0) e limpa a cena bagunçada.
///   2. Pincel Lego 6x6 na Scene View: snap matemático exato em 6.0m (impossível ter fresta), R gira 90°, clique coloca, Shift+clique apaga.
///   3. Configura o Grid Snap nativo da Unity em 6m / 90° + botão pra travar qualquer peça solta no grid exato.
///   4. Tampar Void (Anti-Void): preenche automaticamente anéis de Tile_00_Paredao_Cheio ao redor da sala sem sobrepor nenhuma peça.
///   5. Moldes-Base (só blocos Lego): gera os 8 moldes de sala limpos em KitModular_6x6/Moldes/ para visualizar e editar.
/// </summary>
public class KitLego6x6Tools : EditorWindow
{
    private const string KIT_ROOT = "Assets/_Project/Enviroment/Map/KitModular_6x6";
    private const string FBX_PATH = KIT_ROOT + "/FBX/KitModularnovomapa.fbx";
    private const string PREFABS_FOLDER = KIT_ROOT + "/Prefabs";
    private const string MOLDS_FOLDER = KIT_ROOT + "/Moldes";
    private const string MAT_FOLDER = KIT_ROOT + "/Materials";
    private const string ANTIVOID_CONTAINER_NAME = "AntiVoid";
    private const float TILE_SIZE = 6.0f;

    private struct LegoPieceInfo
    {
        public string exactName;
        public string label;
        public string hint;
    }

    private static readonly LegoPieceInfo[] PIECES = new[]
    {
        new LegoPieceInfo { exactName = "Tile_00_Paredao_Cheio",   label = "00 • Paredão Cheio",   hint = "Fechado (+0.85m)" },
        new LegoPieceInfo { exactName = "Tile_01_Centro_Plano",    label = "01 • Centro Plano",    hint = "4 abertos" },
        new LegoPieceInfo { exactName = "Tile_02_Borda_Reta",      label = "02 • Borda Reta",      hint = "3 abertos + 1 parede" },
        new LegoPieceInfo { exactName = "Tile_03_Canto_Quadrado",  label = "03 • Canto Quadrado",  hint = "2 abertos + quina 90°" },
        new LegoPieceInfo { exactName = "Tile_04_Canto_Circular",  label = "04 • Canto Circular",  hint = "2 abertos + curva" },
        new LegoPieceInfo { exactName = "Tile_05_Diagonal",        label = "05 • Diagonal 45°",    hint = "2 abertos + chanfro" },
        new LegoPieceInfo { exactName = "Tile_06_Canto_Interno",   label = "06 • Canto Interno",   hint = "4 abertos + 1 quina" },
        new LegoPieceInfo { exactName = "Tile_06B_Boca_Corredor",  label = "06B • Boca Corredor",  hint = "Encaixe corredor 6m" },
        new LegoPieceInfo { exactName = "Tile_07_Corredor",        label = "07 • Corredor 6m",     hint = "2 paredes opostas" },
        new LegoPieceInfo { exactName = "Tile_08_Beco_DeadEnd",    label = "08 • Beco DeadEnd",    hint = "1 aberto + 3 paredes" },
        new LegoPieceInfo { exactName = "Tile_09_Curva_Corredor",  label = "09 • Curva Corredor",  hint = "Curva 90° de 1 bloco" },
        new LegoPieceInfo { exactName = "Tile_10_Canto_Concavo",   label = "10 • Canto Côncavo",   hint = "Inverso do Canto Circular (flow)" },
    };

    private Transform salaContainer;
    private int selectedIndex = 1; // Centro Plano
    private int rotationSteps = 0; // 0..3 (* 90°)
    private bool legoBrushActive = false;
    private int antiVoidRings = 3; // 3 * 6m = 18m (cobre 100% da câmera 16:9)
    private bool keepOpenExitsClear = true;
    private Vector2 scrollPos;

    private readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
    private readonly Dictionary<string, bool[]> openSides = new Dictionary<string, bool[]>(); // N, E, S, W
    private readonly Dictionary<string, bool[]> cornerPosts = new Dictionary<string, bool[]>(); // NE, SE, SW, NW
    private Vector2Int hoverCell;
    private bool hasHover;

    [MenuItem("Tools/Plerotus/Lego 6x6 (Montar Salas na Mão)", false, 0)]
    public static void OpenWindow()
    {
        var win = GetWindow<KitLego6x6Tools>("Lego 6x6");
        win.minSize = new Vector2(330f, 640f);
        win.Show();
    }

    private void OnEnable()
    {
        ReloadPrefabs();
        SceneView.duringSceneGui += OnSceneGUI;
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
    }

    private void ReloadPrefabs()
    {
        prefabs.Clear();
        openSides.Clear();
        cornerPosts.Clear();

        // Garante que o bloco procedural Tile_10_Canto_Concavo exista e esteja na versão C1-tangente v2 (R=6.0..6.5m)
        string concavePath = $"{PREFABS_FOLDER}/Tile_10_Canto_Concavo.prefab";
        const string concaveVerKey = "Plerotus_Tile10_Concave_Version";
        const int targetConcaveVer = 2;
        if (AssetDatabase.IsValidFolder(PREFABS_FOLDER) &&
            (AssetDatabase.LoadAssetAtPath<GameObject>(concavePath) == null || EditorPrefs.GetInt(concaveVerKey, 0) < targetConcaveVer))
        {
            GenerateConcaveCornerTilePrefab();
            EditorPrefs.SetInt(concaveVerKey, targetConcaveVer);
        }

        foreach (var p in PIECES)
        {
            string path = $"{PREFABS_FOLDER}/{p.exactName}.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
            {
                prefabs[p.exactName] = prefab;
                openSides[p.exactName] = DetectOpenSides(prefab);
                cornerPosts[p.exactName] = DetectCornerPosts(prefab);
            }
        }
    }

    private void OnGUI()
    {
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
        Color prevBg = GUI.backgroundColor;

        EditorGUILayout.LabelField("Kit Lego 6m × 6m — Montagem Manual Sem Frestas", EditorStyles.boldLabel);

        // ── PASSO 1: SEPARAR OS 11 BLOCOS E LIMPAR CENA ──
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("1. Separar Blocos do FBX & Limpar Cena", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            $"Prefabs Lego prontos: {prefabs.Count}/{PIECES.Length}\n" +
            "Extrai apenas os 11 Tile_00..Tile_09 (pivô 0,0,0, materiais URP) em KitModular_6x6/Prefabs/ e remove a bagunça (Guias/AntiVoid/Preview) da cena atual.",
            prefabs.Count == PIECES.Length ? MessageType.Info : MessageType.Warning);

        GUI.backgroundColor = new Color(0.28f, 0.78f, 0.95f);
        if (GUILayout.Button("Separar/Atualizar os 12 Blocos Lego + Limpar Cena Atual", GUILayout.Height(28)))
        {
            ExtractElevenLegoPrefabsAndCleanScene();
        }
        GUI.backgroundColor = prevBg;

        // ── PASSO 2: SALA ATUAL + SNAP NATIVO DA UNITY ──
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("2. Pasta da Sala & Snap Sem Frestas (6m / 90°)", EditorStyles.boldLabel);
        salaContainer = (Transform)EditorGUILayout.ObjectField("Sala Atual", salaContainer, typeof(Transform), true);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Nova Sala Vazia"))
        {
            CreateEmptySala();
        }
        if (GUILayout.Button("Ativar Grid Snap 6m / 90°"))
        {
            ApplyUnityGridSnap6m();
        }
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Travar Peças da Sala no Grid Exato (Zero Frestas)"))
        {
            if (salaContainer != null) SnapAllChildrenToGrid(salaContainer);
            else EditorUtility.DisplayDialog("Lego 6x6", "Arraste ou crie uma 'Sala Atual' primeiro.", "OK");
        }

        // ── PASSO 3: PINCEL LEGO 6x6 NA SCENE VIEW ──
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("3. Encaixar Peças na Scene View (Tipo Lego)", EditorStyles.boldLabel);

        GUI.backgroundColor = legoBrushActive ? new Color(0.25f, 0.85f, 0.50f) : prevBg;
        if (GUILayout.Button(legoBrushActive ? "● MODO LEGO ATIVO (Clique p/ Desligar)" : "Ativar Modo Lego na Scene View", GUILayout.Height(28)))
        {
            if (prefabs.Count < PIECES.Length)
                ExtractElevenLegoPrefabsAndCleanScene();

            legoBrushActive = !legoBrushActive;
            if (legoBrushActive && salaContainer == null)
                CreateEmptySala();

            SceneView.RepaintAll();
        }
        GUI.backgroundColor = prevBg;

        if (legoBrushActive)
        {
            EditorGUILayout.HelpBox(
                "• Clique Esquerdo: Encaixa / Substitui peça no grid exato de 6m\n" +
                "• Shift + Clique Esquerdo: Apaga peça\n" +
                "• Tecla R: Gira 90° (setas ciano = lados abertos)\n" +
                "• Ctrl + Z: Desfaz",
                MessageType.None);
        }

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField($"Rotação: {rotationSteps * 90}°", GUILayout.Width(100));
        if (GUILayout.Button("Girar -90°")) { rotationSteps = (rotationSteps + 3) % 4; SceneView.RepaintAll(); }
        if (GUILayout.Button("Girar +90° (R)")) { rotationSteps = (rotationSteps + 1) % 4; SceneView.RepaintAll(); }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(4);
        for (int i = 0; i < PIECES.Length; i++)
        {
            var p = PIECES[i];
            GUI.backgroundColor = (i == selectedIndex) ? new Color(0.35f, 0.72f, 1.0f) : prevBg;
            if (GUILayout.Button($"{p.label}   ({p.hint})", GUILayout.Height(22)))
            {
                selectedIndex = i;
                if (prefabs.Count == PIECES.Length)
                {
                    legoBrushActive = true;
                    if (salaContainer == null) CreateEmptySala();
                }
                SceneView.RepaintAll();
            }
        }
        GUI.backgroundColor = prevBg;

        // ── PASSO 4: TAMPAR VOID (ANTI-VOID AUTOMÁTICO) ──
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("4. Tampar Void (Anti-Void ao Redor da Sala)", EditorStyles.boldLabel);
        antiVoidRings = EditorGUILayout.IntSlider("Anéis Anti-Void (×6m)", antiVoidRings, 1, 5);
        keepOpenExitsClear = EditorGUILayout.ToggleLeft("Deixar passagens abertas livres (não tampar portas/corredores)", keepOpenExitsClear);

        EditorGUILayout.BeginHorizontal();
        GUI.backgroundColor = new Color(0.58f, 0.45f, 0.95f);
        if (GUILayout.Button($"Tampar Void ({antiVoidRings * 6}m)", GUILayout.Height(28)))
        {
            if (salaContainer != null) FillAntiVoidAroundSala(salaContainer, antiVoidRings, keepOpenExitsClear);
            else EditorUtility.DisplayDialog("Lego 6x6", "Selecione ou crie uma 'Sala Atual' com blocos primeiro.", "OK");
        }
        GUI.backgroundColor = prevBg;

        if (GUILayout.Button("Limpar Anti-Void", GUILayout.Height(28), GUILayout.Width(120)))
        {
            if (salaContainer != null) ClearAntiVoid(salaContainer);
        }
        EditorGUILayout.EndHorizontal();

        // ── PASSO 5: MOLDES-BASE (SÓ BLOCOS LEGO, SEM DECORAÇÃO) ──
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("5. Moldes-Base de Salas (Só Blocos Lego)", EditorStyles.boldLabel);
        GUI.backgroundColor = new Color(0.95f, 0.72f, 0.28f);
        if (GUILayout.Button("Gerar Todos os 8 Moldes-Base (Salvar em Moldes/ + Vitrine)", GUILayout.Height(30)))
        {
            GenerateAllBaseMoldsShowcase();
        }
        GUI.backgroundColor = prevBg;

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("SafeRoom 3×3"))     SpawnSingleMoldAsActive("Molde_01_SafeRoom_3x3", BuildMold_SafeRoom);
        if (GUILayout.Button("Estreito 1×3"))     SpawnSingleMoldAsActive("Molde_02_Transicao_Reta_1x3", BuildMold_CorridorStraight);
        if (GUILayout.Button("Curva L"))          SpawnSingleMoldAsActive("Molde_03_Transicao_Curva_L", BuildMold_CorridorCurveL);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Arena 4×3"))        SpawnSingleMoldAsActive("Molde_04_Arena_Media_4x3", BuildMold_ArenaMedium);
        if (GUILayout.Button("Arena em L"))       SpawnSingleMoldAsActive("Molde_05_Arena_L_Bifurcada", BuildMold_ArenaL);
        if (GUILayout.Button("Mega Arena 5×4"))   SpawnSingleMoldAsActive("Molde_06_Mega_Arena_5x4", BuildMold_MegaArena);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("ExitRoom 3×3"))     SpawnSingleMoldAsActive("Molde_07_ExitRoom_3x3", BuildMold_ExitRoom);
        if (GUILayout.Button("DeadEnd 1×1"))      SpawnSingleMoldAsActive("Molde_08_DeadEnd_1x1", BuildMold_DeadEnd);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndScrollView();
    }

    // =========================================================================
    // 1. EXTRAIR APENAS OS 11 BLOCOS LEGO DO FBX + LIMPAR A CENA ATUAL
    // =========================================================================
    private void ExtractElevenLegoPrefabsAndCleanScene()
    {
        GameObject fbxRoot = AssetDatabase.LoadAssetAtPath<GameObject>(FBX_PATH);
        if (fbxRoot == null)
        {
            EditorUtility.DisplayDialog("FBX não encontrado",
                $"Não encontrei '{FBX_PATH}'. Verifique se o arquivo está nessa pasta.", "OK");
            return;
        }

        Material mPiso    = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_FOLDER}/M_Biome6x6_Piso.mat");
        Material mParede  = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_FOLDER}/M_Biome6x6_Parede.mat");
        Material mLateral = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_FOLDER}/M_Biome6x6_Lateral.mat");

        ModelImporter importer = AssetImporter.GetAtPath(FBX_PATH) as ModelImporter;
        if (importer != null && mPiso != null && mParede != null && mLateral != null)
        {
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_Piso_Base"), mPiso);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_Parede_Base"), mParede);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_Bloco_Lateral"), mLateral);
            importer.SaveAndReimport();
            fbxRoot = AssetDatabase.LoadAssetAtPath<GameObject>(FBX_PATH);
        }

        if (!AssetDatabase.IsValidFolder(PREFABS_FOLDER))
        {
            Directory.CreateDirectory(PREFABS_FOLDER);
            AssetDatabase.Refresh();
        }

        GameObject tempRoot = (GameObject)PrefabUtility.InstantiatePrefab(fbxRoot);
        int extracted = 0;

        try
        {
            var wantedSet = new HashSet<string>();
            foreach (var p in PIECES) wantedSet.Add(p.exactName);

            foreach (Transform child in tempRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!wantedSet.Contains(child.name)) continue;

                MeshFilter srcMf = child.GetComponent<MeshFilter>();
                MeshRenderer srcMr = child.GetComponent<MeshRenderer>();
                if (srcMf == null || srcMf.sharedMesh == null) continue;

                GameObject pieceRoot = new GameObject(child.name);
                pieceRoot.transform.position = Vector3.zero;
                pieceRoot.transform.rotation = Quaternion.identity;
                pieceRoot.transform.localScale = Vector3.one;

                GameObject visual = new GameObject("Mesh");
                visual.transform.SetParent(pieceRoot.transform, false);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = child.rotation;
                visual.transform.localScale = child.lossyScale;

                MeshFilter mf = visual.AddComponent<MeshFilter>();
                mf.sharedMesh = srcMf.sharedMesh;

                MeshRenderer mr = visual.AddComponent<MeshRenderer>();
                if (srcMr != null)
                {
                    mr.sharedMaterials = srcMr.sharedMaterials;
                }

                Bounds b = mr.bounds;
                Vector3 centerOffset = new Vector3(-b.center.x, 0f, -b.center.z);
                if (centerOffset.sqrMagnitude > 0.0001f)
                    visual.transform.localPosition += centerOffset;

                string prefabPath = $"{PREFABS_FOLDER}/{child.name}.prefab";
                PrefabUtility.SaveAsPrefabAsset(pieceRoot, prefabPath);
                DestroyImmediate(pieceRoot);
                extracted++;
            }
        }
        finally
        {
            DestroyImmediate(tempRoot);
        }

        GenerateConcaveCornerTilePrefab();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        ReloadPrefabs();

        int cleanedInScene = CleanClutterFromCurrentScene();
        ApplyUnityGridSnap6m();

        if (salaContainer == null) CreateEmptySala();

        Debug.Log($"[Lego 6x6] {extracted}/11 Prefabs Lego limpos salvos em '{PREFABS_FOLDER}'. Itens de bagunça removidos da cena: {cleanedInScene}. Grid Snap travado em 6m / 90°!");
        EditorUtility.DisplayDialog("Blocos Lego Separados!",
            $"Pronto!\n\n• {extracted}/11 blocos limpos salvos em:\n  {PREFABS_FOLDER}\n• {cleanedInScene} objeto(s) de bagunça removidos da cena.\n• Grid Snap da Unity configurado para 6m e 90°.\n\nAgora é só clicar em 'Ativar Modo Lego na Scene View', 'Tampar Void' ou gerar os Moldes-Base!",
            "Show!");
    }

    private static int CleanClutterFromCurrentScene()
    {
        int removed = 0;
        var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        foreach (GameObject go in roots)
        {
            if (go == null) continue;
            string n = go.name;
            if (n.StartsWith("KitModularnovomapa", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Guia_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("AntiVoid_", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Ref_Astronauta", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Preview_", StringComparison.OrdinalIgnoreCase))
            {
                Undo.DestroyObjectImmediate(go);
                removed++;
            }
        }
        return removed;
    }

    // =========================================================================
    // 2. GRID SNAP NATIVO (6M / 90°) + REALINHAMENTO ZERO FRESTAS
    // =========================================================================
    private static void ApplyUnityGridSnap6m()
    {
        EditorSnapSettings.move = new Vector3(TILE_SIZE, 0.5f, TILE_SIZE);
        EditorSnapSettings.rotate = 90f;
        EditorSnapSettings.gridSnapEnabled = true;
        SceneView.RepaintAll();
        Debug.Log("[Lego 6x6] Grid Snap nativo da Unity configurado: Move = (6, 0.5, 6), Rotate = 90°.");
    }

    private void CreateEmptySala()
    {
        GameObject go = new GameObject("Sala_Lego_6x6");
        go.transform.position = Vector3.zero;
        Undo.RegisterCreatedObjectUndo(go, "Criar Sala Lego 6x6");
        salaContainer = go.transform;
        Selection.activeGameObject = go;
    }

    private static void SnapAllChildrenToGrid(Transform root)
    {
        int snapped = 0;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform ch = root.GetChild(i);
            if (ch.name == ANTIVOID_CONTAINER_NAME) continue;
            Undo.RecordObject(ch, "Alinhar Peças no Grid 6m");
            Vector3 p = ch.localPosition;
            ch.localPosition = new Vector3(
                Mathf.Round(p.x / TILE_SIZE) * TILE_SIZE,
                0f,
                Mathf.Round(p.z / TILE_SIZE) * TILE_SIZE);

            float yRot = Mathf.Round(ch.localEulerAngles.y / 90f) * 90f;
            ch.localRotation = Quaternion.Euler(0f, yRot, 0f);
            snapped++;
        }
        Debug.Log($"[Lego 6x6] {snapped} peças travadas exatamente em múltiplos de 6m e 90° (zero frestas).");
    }

    // =========================================================================
    // 3. PINCEL LEGO NA SCENE VIEW (SNAP EXATO 6M + SETAS CIANO + TECLA R)
    // =========================================================================
    private void OnSceneGUI(SceneView sceneView)
    {
        if (!legoBrushActive || salaContainer == null) return;
        Event e = Event.current;
        if (e == null) return;

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.R)
        {
            rotationSteps = (rotationSteps + 1) % 4;
            e.Use();
            Repaint();
            sceneView.Repaint();
            return;
        }

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        Plane floorPlane = new Plane(Vector3.up, salaContainer.position);
        if (floorPlane.Raycast(ray, out float enter))
        {
            Vector3 local = ray.GetPoint(enter) - salaContainer.position;
            hoverCell = new Vector2Int(
                Mathf.RoundToInt(local.x / TILE_SIZE),
                Mathf.RoundToInt(local.z / TILE_SIZE));
            hasHover = true;
        }
        else
        {
            hasHover = false;
        }

        if (!hasHover) return;

        DrawGhost(hoverCell);

        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(controlId);
        }
        else if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
        {
            if (e.shift)
                EraseAt(salaContainer, hoverCell);
            else
                PlaceAt(salaContainer, hoverCell, PIECES[selectedIndex].exactName, rotationSteps);
            e.Use();
        }

        if (e.type == EventType.MouseMove)
            sceneView.Repaint();
    }

    private void DrawGhost(Vector2Int cell)
    {
        var piece = PIECES[selectedIndex];
        Vector3 center = salaContainer.position + new Vector3(cell.x * TILE_SIZE, 0.05f, cell.y * TILE_SIZE);
        Vector3[] dirs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };

        Handles.color = Event.current.shift ? new Color(1f, 0.25f, 0.25f, 0.9f) : new Color(0.1f, 0.92f, 1f, 0.95f);
        Handles.DrawWireCube(center, new Vector3(TILE_SIZE, 0.08f, TILE_SIZE));

        if (!Event.current.shift && openSides.TryGetValue(piece.exactName, out bool[] baseOpen))
        {
            for (int s = 0; s < 4; s++)
            {
                int srcSide = (s - rotationSteps + 4) % 4;
                if (!baseOpen[srcSide]) continue;
                Vector3 dir = dirs[s];
                Vector3 edgeMid = center + dir * (TILE_SIZE * 0.5f - 0.15f);
                Handles.DrawLine(edgeMid - dir * 0.9f, edgeMid);
                Handles.ConeHandleCap(0, edgeMid - dir * 0.15f, Quaternion.LookRotation(dir), 0.45f, EventType.Repaint);
            }
        }

        Handles.Label(center + Vector3.up * 0.45f, $"{piece.label} [{rotationSteps * 90}°]\nGrid ({cell.x}, {cell.y})");
    }

    private void PlaceAt(Transform root, Vector2Int cell, string pieceName, int rotSteps)
    {
        if (!prefabs.TryGetValue(pieceName, out GameObject prefab)) return;

        EraseAt(root, cell);

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
        inst.name = $"Cell_{cell.x}_{cell.y}_{pieceName}";
        inst.transform.localPosition = new Vector3(cell.x * TILE_SIZE, 0f, cell.y * TILE_SIZE);
        inst.transform.localRotation = Quaternion.Euler(0f, rotSteps * 90f, 0f);
        inst.transform.localScale = Vector3.one;
        Undo.RegisterCreatedObjectUndo(inst, "Encaixar Bloco Lego 6x6");
    }

    private static void EraseAt(Transform root, Vector2Int cell)
    {
        EraseInContainer(root, cell, skipAntiVoidFolder: true);

        Transform antiVoid = root.Find(ANTIVOID_CONTAINER_NAME);
        if (antiVoid != null)
            EraseInContainer(antiVoid, cell, skipAntiVoidFolder: false);
    }

    private static void EraseInContainer(Transform container, Vector2Int cell, bool skipAntiVoidFolder)
    {
        string prefix = $"Cell_{cell.x}_{cell.y}_";
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            Transform ch = container.GetChild(i);
            if (skipAntiVoidFolder && ch.name == ANTIVOID_CONTAINER_NAME) continue;
            Vector3 p = ch.localPosition;
            bool sameGrid = Mathf.RoundToInt(p.x / TILE_SIZE) == cell.x && Mathf.RoundToInt(p.z / TILE_SIZE) == cell.y;
            if (ch.name.StartsWith(prefix, StringComparison.Ordinal) || sameGrid)
                Undo.DestroyObjectImmediate(ch.gameObject);
        }
    }

    // =========================================================================
    // 4. TAMPAR VOID (ANTI-VOID AUTOMÁTICO COM TILE_00_PAREDAO_CHEIO)
    // =========================================================================
    private void FillAntiVoidAroundSala(Transform root, int rings, bool respectOpenExits)
    {
        if (!prefabs.TryGetValue("Tile_00_Paredao_Cheio", out GameObject solidPrefab))
        {
            ReloadPrefabs();
            if (!prefabs.TryGetValue("Tile_00_Paredao_Cheio", out solidPrefab))
            {
                EditorUtility.DisplayDialog("Bloco faltando",
                    "Clique primeiro em 'Separar os 11 Blocos Lego' para gerar Tile_00_Paredao_Cheio.prefab.", "OK");
                return;
            }
        }

        HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
        List<(Vector2Int cell, string pieceName, int rotSteps)> placedTiles = new List<(Vector2Int, string, int)>();

        for (int i = 0; i < root.childCount; i++)
        {
            Transform ch = root.GetChild(i);
            if (ch.name == ANTIVOID_CONTAINER_NAME) continue;
            if (ch.GetComponentInChildren<MeshRenderer>() == null) continue;

            Vector2Int cell = new Vector2Int(
                Mathf.RoundToInt(ch.localPosition.x / TILE_SIZE),
                Mathf.RoundToInt(ch.localPosition.z / TILE_SIZE));
            occupied.Add(cell);

            string pieceName = DetectPieceName(ch.name);
            int rot = Mathf.RoundToInt(ch.localEulerAngles.y / 90f) % 4;
            if (rot < 0) rot += 4;
            placedTiles.Add((cell, pieceName, rot));
        }

        if (occupied.Count == 0)
        {
            EditorUtility.DisplayDialog("Lego 6x6", "Coloque pelo menos 1 bloco na sala antes de tampar o void.", "OK");
            return;
        }

        HashSet<Vector2Int> openExitCells = new HashSet<Vector2Int>();
        if (respectOpenExits)
        {
            Vector2Int[] stepDirs = { new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(0, -1), new Vector2Int(-1, 0) };
            foreach (var item in placedTiles)
            {
                if (string.IsNullOrEmpty(item.pieceName) || !openSides.TryGetValue(item.pieceName, out bool[] baseOpen))
                    continue;

                for (int s = 0; s < 4; s++)
                {
                    int srcSide = (s - item.rotSteps + 4) % 4;
                    if (!baseOpen[srcSide]) continue;

                    Vector2Int neighbor = item.cell + stepDirs[s];
                    if (occupied.Contains(neighbor)) continue;

                    for (int step = 1; step <= rings; step++)
                        openExitCells.Add(item.cell + stepDirs[s] * step);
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
                    Vector2Int cand = new Vector2Int(c.x + dx, c.y + dz);
                    if (!occupied.Contains(cand) && !openExitCells.Contains(cand))
                        antiVoidCells.Add(cand);
                }
            }
        }

        ClearAntiVoid(root);

        GameObject avObj = new GameObject(ANTIVOID_CONTAINER_NAME);
        avObj.transform.SetParent(root, false);
        avObj.transform.localPosition = Vector3.zero;
        avObj.transform.localRotation = Quaternion.identity;
        Undo.RegisterCreatedObjectUndo(avObj, "Criar AntiVoid");

        foreach (var c in antiVoidCells)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(solidPrefab, avObj.transform);
            inst.name = $"AntiVoid_{c.x}_{c.y}";
            inst.transform.localPosition = new Vector3(c.x * TILE_SIZE, 0f, c.y * TILE_SIZE);
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            GameObjectUtility.SetStaticEditorFlags(inst, StaticEditorFlags.BatchingStatic);
            Undo.RegisterCreatedObjectUndo(inst, "Preencher AntiVoid");
        }

        Debug.Log($"[Lego 6x6] Void tampado com {antiVoidCells.Count} blocos Tile_00_Paredao_Cheio ({rings * 6}m) em '{root.name}/{ANTIVOID_CONTAINER_NAME}' (zero sobreposição!).");
    }

    private static void ClearAntiVoid(Transform root)
    {
        Transform av = root.Find(ANTIVOID_CONTAINER_NAME);
        if (av != null)
            Undo.DestroyObjectImmediate(av.gameObject);
    }

    // =========================================================================
    // 5. MOLDES-BASE DE SALAS (APENAS OS BLOCOS LEGO ENCAIXADOS, ZERO LIXO!)
    // =========================================================================
    private bool EnsurePrefabsReady()
    {
        if (prefabs.Count < PIECES.Length) ReloadPrefabs();
        if (prefabs.Count < PIECES.Length)
        {
            EditorUtility.DisplayDialog("Lego 6x6", "Clique primeiro em 'Separar os 11 Blocos Lego' na Seção 1.", "OK");
            return false;
        }
        return true;
    }

    private void SpawnSingleMoldAsActive(string moldName, Action<Transform> builder)
    {
        if (!EnsurePrefabsReady()) return;

        GameObject root = new GameObject(moldName);
        root.transform.position = Vector3.zero;
        Undo.RegisterCreatedObjectUndo(root, $"Criar {moldName}");

        builder(root.transform);

        salaContainer = root.transform;
        Selection.activeGameObject = root;
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log($"[Lego 6x6] Molde '{moldName}' criado na cena e definido como Sala Atual (pronto para editar ou clicar em Tampar Void!).");
    }

    private void GenerateAllBaseMoldsShowcase()
    {
        if (!EnsurePrefabsReady()) return;

        if (!AssetDatabase.IsValidFolder(MOLDS_FOLDER))
        {
            Directory.CreateDirectory(MOLDS_FOLDER);
            AssetDatabase.Refresh();
        }

        // Remove vitrine anterior se já existir na cena
        GameObject oldShowcase = GameObject.Find("Vitrine_Moldes_6x6");
        if (oldShowcase != null) Undo.DestroyObjectImmediate(oldShowcase);

        GameObject showcase = new GameObject("Vitrine_Moldes_6x6");
        Undo.RegisterCreatedObjectUndo(showcase, "Criar Vitrine dos 8 Moldes 6x6");

        var defs = new (string name, Vector3 pos, Action<Transform> build)[]
        {
            ("Molde_01_SafeRoom_3x3",         new Vector3(0f,   0f, 0f),  BuildMold_SafeRoom),
            ("Molde_02_Transicao_Reta_1x3",   new Vector3(30f,  0f, 6f),  BuildMold_CorridorStraight),
            ("Molde_03_Transicao_Curva_L",    new Vector3(60f,  0f, 6f),  BuildMold_CorridorCurveL),
            ("Molde_04_Arena_Media_4x3",      new Vector3(84f,  0f, 0f),  BuildMold_ArenaMedium),
            ("Molde_05_Arena_L_Bifurcada",    new Vector3(0f,   0f, 36f), BuildMold_ArenaL),
            ("Molde_06_Mega_Arena_5x4",       new Vector3(48f,  0f, 36f), BuildMold_MegaArena),
            ("Molde_07_ExitRoom_3x3",         new Vector3(96f,  0f, 36f), BuildMold_ExitRoom),
            ("Molde_08_DeadEnd_1x1",          new Vector3(126f, 0f, 42f), BuildMold_DeadEnd),
        };

        foreach (var d in defs)
        {
            GameObject moldObj = new GameObject(d.name);
            moldObj.transform.SetParent(showcase.transform, false);
            moldObj.transform.localPosition = Vector3.zero;
            d.build(moldObj.transform);

            string prefabPath = $"{MOLDS_FOLDER}/{d.name}.prefab";
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(moldObj, prefabPath);
            DestroyImmediate(moldObj);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(savedPrefab, showcase.transform);
            inst.transform.localPosition = d.pos;
            Undo.RegisterCreatedObjectUndo(inst, $"Instanciar {d.name}");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeGameObject = showcase;
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();

        Debug.Log($"[Lego 6x6] 8 Moldes-Base salvos em '{MOLDS_FOLDER}' e exibidos lado a lado em 'Vitrine_Moldes_6x6'!");
    }

    // ── Definição exata de cada Molde-Base (auto-calibrada pelos vértices reais!) ──

    private void PlaceOpen(Transform root, int gx, int gz, string piece, bool n, bool e, bool s, bool w)
    {
        PlaceAt(root, new Vector2Int(gx, gz), piece, FindRotByOpenMask(piece, n, e, s, w));
    }

    private void PlacePosts(Transform root, int gx, int gz, string piece, bool ne, bool se, bool sw, bool nw)
    {
        PlaceAt(root, new Vector2Int(gx, gz), piece, FindRotByCornerPosts(piece, ne, se, sw, nw));
    }

    private void BuildMold_SafeRoom(Transform root)
    {
        // 3x3 (18m x 18m) com saída +X em (2,1)
        PlaceOpen(root, 0, 2, "Tile_04_Canto_Circular", false, true,  true,  false);
        PlaceOpen(root, 1, 2, "Tile_02_Borda_Reta",     false, true,  true,  true);
        PlaceOpen(root, 2, 2, "Tile_04_Canto_Circular", false, false, true,  true);

        PlaceOpen(root,  0, 1, "Tile_02_Borda_Reta",     true, true, true, false);
        PlaceAt(root, new Vector2Int(1, 1), "Tile_01_Centro_Plano", 0);
        PlacePosts(root, 2, 1, "Tile_06B_Boca_Corredor", true, true, false, false);

        PlaceOpen(root, 0, 0, "Tile_04_Canto_Circular", true,  true,  false, false);
        PlaceOpen(root, 1, 0, "Tile_02_Borda_Reta",     true,  true,  false, true);
        PlaceOpen(root, 2, 0, "Tile_04_Canto_Circular", true,  false, false, true);
    }

    private void BuildMold_CorridorStraight(Transform root)
    {
        // 3x1 (18m x 6m) Entrada -X -> Saída +X
        PlaceOpen(root, 0, 0, "Tile_07_Corredor", false, true, false, true);
        PlaceOpen(root, 1, 0, "Tile_07_Corredor", false, true, false, true);
        PlaceOpen(root, 2, 0, "Tile_07_Corredor", false, true, false, true);
    }

    private void BuildMold_CorridorCurveL(Transform root)
    {
        // Entrada -X -> Curva 90° -> Saída +Z
        PlaceOpen(root, 0, 0, "Tile_07_Corredor",       false, true,  false, true);
        PlaceOpen(root, 1, 0, "Tile_09_Curva_Corredor", true,  false, false, true);
        PlaceOpen(root, 1, 1, "Tile_07_Corredor",       true,  false, true,  false);
    }

    private void BuildMold_ArenaMedium(Transform root)
    {
        // 4x3 (24m x 18m) Entrada -X -> Saída +X
        PlaceOpen(root, 0, 2, "Tile_04_Canto_Circular", false, true,  true, false);
        PlaceOpen(root, 1, 2, "Tile_02_Borda_Reta",     false, true,  true, true);
        PlaceOpen(root, 2, 2, "Tile_02_Borda_Reta",     false, true,  true, true);
        PlaceOpen(root, 3, 2, "Tile_05_Diagonal",       false, false, true, true);

        PlacePosts(root, 0, 1, "Tile_06B_Boca_Corredor", false, false, true, true);
        PlaceAt(root, new Vector2Int(1, 1), "Tile_01_Centro_Plano", 0);
        PlaceAt(root, new Vector2Int(2, 1), "Tile_01_Centro_Plano", 1);
        PlacePosts(root, 3, 1, "Tile_06B_Boca_Corredor", true, true, false, false);

        PlaceOpen(root, 0, 0, "Tile_05_Diagonal",       true, true,  false, false);
        PlaceOpen(root, 1, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 2, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 3, 0, "Tile_04_Canto_Circular", true, false, false, true);
    }

    private void BuildMold_ArenaL(Transform root)
    {
        // Formato L (5x5 com recorte NW via Canto Interno) — Entrada -X, Saída +X e Saída +Z
        PlaceOpen(root,  2, 4, "Tile_04_Canto_Circular", false, true,  true, false);
        PlacePosts(root, 3, 4, "Tile_06B_Boca_Corredor", true,  false, false, true); // Saída +Z
        PlaceOpen(root,  4, 4, "Tile_04_Canto_Circular", false, false, true, true);

        PlaceOpen(root, 2, 3, "Tile_02_Borda_Reta", true, true,  true, false);
        PlaceAt(root, new Vector2Int(3, 3), "Tile_01_Centro_Plano", 0);
        PlaceOpen(root, 4, 3, "Tile_02_Borda_Reta", true, false, true, true);

        PlaceOpen(root,  0, 2, "Tile_04_Canto_Circular", false, true,  true, false);
        PlaceOpen(root,  1, 2, "Tile_02_Borda_Reta",     false, true,  true, true);
        PlacePosts(root, 2, 2, "Tile_06_Canto_Interno",  false, false, false, true); // Quina interna NW
        PlaceAt(root, new Vector2Int(3, 2), "Tile_01_Centro_Plano", 1);
        PlaceOpen(root,  4, 2, "Tile_02_Borda_Reta",     true,  false, true, true);

        PlacePosts(root, 0, 1, "Tile_06B_Boca_Corredor", false, false, true, true); // Entrada -X
        PlaceAt(root, new Vector2Int(1, 1), "Tile_01_Centro_Plano", 2);
        PlaceAt(root, new Vector2Int(2, 1), "Tile_01_Centro_Plano", 3);
        PlaceAt(root, new Vector2Int(3, 1), "Tile_01_Centro_Plano", 0);
        PlacePosts(root, 4, 1, "Tile_06B_Boca_Corredor", true, true, false, false); // Saída +X

        PlaceOpen(root, 0, 0, "Tile_05_Diagonal",       true, true,  false, false);
        PlaceOpen(root, 1, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 2, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 3, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 4, 0, "Tile_04_Canto_Circular", true, false, false, true);
    }

    private void BuildMold_MegaArena(Transform root)
    {
        // 5x4 (30m x 24m) + nicho DeadEnd ao Norte (2,4) — Entrada -X -> Saída +X
        PlaceOpen(root, 2, 4, "Tile_08_Beco_DeadEnd", false, false, true, false);

        PlaceOpen(root,  0, 3, "Tile_04_Canto_Circular", false, true,  true, false);
        PlaceOpen(root,  1, 3, "Tile_02_Borda_Reta",     false, true,  true, true);
        PlacePosts(root, 2, 3, "Tile_06B_Boca_Corredor", true,  false, false, true); // Boca do nicho Norte
        PlaceOpen(root,  3, 3, "Tile_02_Borda_Reta",     false, true,  true, true);
        PlaceOpen(root,  4, 3, "Tile_05_Diagonal",       false, false, true, true);

        PlacePosts(root, 0, 2, "Tile_06B_Boca_Corredor", false, false, true, true); // Entrada -X
        PlaceAt(root, new Vector2Int(1, 2), "Tile_01_Centro_Plano", 0);
        PlaceAt(root, new Vector2Int(2, 2), "Tile_01_Centro_Plano", 1);
        PlaceAt(root, new Vector2Int(3, 2), "Tile_01_Centro_Plano", 2);
        PlacePosts(root, 4, 2, "Tile_06B_Boca_Corredor", true, true, false, false); // Saída +X

        PlaceOpen(root, 0, 1, "Tile_02_Borda_Reta", true, true,  true, false);
        PlaceAt(root, new Vector2Int(1, 1), "Tile_01_Centro_Plano", 3);
        PlaceAt(root, new Vector2Int(2, 1), "Tile_01_Centro_Plano", 0);
        PlaceAt(root, new Vector2Int(3, 1), "Tile_01_Centro_Plano", 1);
        PlaceOpen(root, 4, 1, "Tile_02_Borda_Reta", true, false, true, true);

        PlaceOpen(root, 0, 0, "Tile_05_Diagonal",       true, true,  false, false);
        PlaceOpen(root, 1, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 2, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 3, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 4, 0, "Tile_04_Canto_Circular", true, false, false, true);
    }

    private void BuildMold_ExitRoom(Transform root)
    {
        // 3x3 (18m x 18m) Entrada -X, fundo +X fechado pro Portal
        PlaceOpen(root, 0, 2, "Tile_04_Canto_Circular", false, true,  true, false);
        PlaceOpen(root, 1, 2, "Tile_02_Borda_Reta",     false, true,  true, true);
        PlaceOpen(root, 2, 2, "Tile_05_Diagonal",       false, false, true, true);

        PlacePosts(root, 0, 1, "Tile_06B_Boca_Corredor", false, false, true, true);
        PlaceAt(root, new Vector2Int(1, 1), "Tile_01_Centro_Plano", 0);
        PlaceOpen(root,  2, 1, "Tile_02_Borda_Reta",     true, false, true, true);

        PlaceOpen(root, 0, 0, "Tile_04_Canto_Circular", true, true,  false, false);
        PlaceOpen(root, 1, 0, "Tile_02_Borda_Reta",     true, true,  false, true);
        PlaceOpen(root, 2, 0, "Tile_05_Diagonal",       true, false, false, true);
    }

    private void BuildMold_DeadEnd(Transform root)
    {
        // 1x1 aberto no Oeste (-X) pra tampar saídas +X sobrando
        PlaceOpen(root, 0, 0, "Tile_08_Beco_DeadEnd", false, false, false, true);
    }

    // =========================================================================
    // DETECÇÃO DE LADOS ABERTOS E QUINAS INTERNAS NOS PREFABS EXTRAÍDOS
    // =========================================================================
    private int FindRotByOpenMask(string pieceName, bool n, bool e, bool s, bool w)
    {
        if (!openSides.TryGetValue(pieceName, out bool[] baseOpen)) return 0;
        bool[] target = { n, e, s, w };
        for (int rot = 0; rot < 4; rot++)
        {
            bool ok = true;
            for (int side = 0; side < 4; side++)
            {
                if (baseOpen[(side - rot + 4) % 4] != target[side]) { ok = false; break; }
            }
            if (ok) return rot;
        }
        return 0;
    }

    private int FindRotByCornerPosts(string pieceName, bool ne, bool se, bool sw, bool nw)
    {
        if (!cornerPosts.TryGetValue(pieceName, out bool[] basePosts)) return 0;
        bool[] target = { ne, se, sw, nw };
        for (int rot = 0; rot < 4; rot++)
        {
            bool ok = true;
            for (int c = 0; c < 4; c++)
            {
                if (basePosts[(c - rot + 4) % 4] != target[c]) { ok = false; break; }
            }
            if (ok) return rot;
        }
        return 0;
    }

    private static string DetectPieceName(string objName)
    {
        foreach (var p in PIECES)
        {
            if (objName.Contains(p.exactName))
                return p.exactName;
        }
        return null;
    }

    private static bool[] DetectOpenSides(GameObject prefab)
    {
        bool[] open = new bool[4]; // N, E, S, W
        MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return open;

        Vector3[] verts = mf.sharedMesh.vertices;
        Matrix4x4 mat = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;

        float[] maxY = { -99f, -99f, -99f, -99f };
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p = mat.MultiplyPoint3x4(verts[i]);
            if (p.y < -0.25f) continue;
            if (p.z > 2.75f && Mathf.Abs(p.x) < 0.45f) maxY[0] = Mathf.Max(maxY[0], p.y);
            if (p.x > 2.75f && Mathf.Abs(p.z) < 0.45f) maxY[1] = Mathf.Max(maxY[1], p.y);
            if (p.z < -2.75f && Mathf.Abs(p.x) < 0.45f) maxY[2] = Mathf.Max(maxY[2], p.y);
            if (p.x < -2.75f && Mathf.Abs(p.z) < 0.45f) maxY[3] = Mathf.Max(maxY[3], p.y);
        }
        for (int s = 0; s < 4; s++)
            open[s] = maxY[s] > -10f && maxY[s] < 0.25f;
        return open;
    }

    private static bool[] DetectCornerPosts(GameObject prefab)
    {
        bool[] posts = new bool[4]; // 0=NE, 1=SE, 2=SW, 3=NW
        MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return posts;

        Vector3[] verts = mf.sharedMesh.vertices;
        Matrix4x4 mat = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p = mat.MultiplyPoint3x4(verts[i]);
            if (p.y < 0.45f) continue;
            if (p.x > 2.6f && p.z > 2.6f)  posts[0] = true;
            if (p.x > 2.6f && p.z < -2.6f) posts[1] = true;
            if (p.x < -2.6f && p.z < -2.6f) posts[2] = true;
            if (p.x < -2.6f && p.z > 2.6f) posts[3] = true;
        }
        return posts;
    }

    // =========================================================================
    // 6. GERADOR DE MALHA POLAR SUAVE — TILE_10_CANTO_CONCAVO (INVERSO DO 04)
    // =========================================================================
    private static void GenerateConcaveCornerTilePrefab()
    {
        if (!AssetDatabase.IsValidFolder(PREFABS_FOLDER))
        {
            Directory.CreateDirectory(PREFABS_FOLDER);
            AssetDatabase.Refresh();
        }

        Mesh mesh = BuildConcaveCornerMesh();
        string meshPath = $"{PREFABS_FOLDER}/Tile_10_Canto_Concavo_Mesh.asset";
        Mesh existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existingMesh != null)
        {
            existingMesh.Clear();
            EditorUtility.CopySerialized(mesh, existingMesh);
            DestroyImmediate(mesh);
            mesh = existingMesh;
            EditorUtility.SetDirty(mesh);
        }
        else
        {
            AssetDatabase.CreateAsset(mesh, meshPath);
        }

        Material mPiso    = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_FOLDER}/M_Biome6x6_Piso.mat");
        Material mParede  = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_FOLDER}/M_Biome6x6_Parede.mat");
        Material mLateral = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_FOLDER}/M_Biome6x6_Lateral.mat");

        GameObject pieceRoot = new GameObject("Tile_10_Canto_Concavo");
        pieceRoot.transform.position = Vector3.zero;
        pieceRoot.transform.rotation = Quaternion.identity;
        pieceRoot.transform.localScale = Vector3.one;

        GameObject visual = new GameObject("Mesh");
        visual.transform.SetParent(pieceRoot.transform, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        visual.transform.localScale = Vector3.one;

        MeshFilter mf = visual.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = visual.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { mPiso, mParede, mLateral };

        string prefabPath = $"{PREFABS_FOLDER}/Tile_10_Canto_Concavo.prefab";
        PrefabUtility.SaveAsPrefabAsset(pieceRoot, prefabPath);
        DestroyImmediate(pieceRoot);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Lego 6x6] Novo bloco 'Tile_10_Canto_Concavo' (inverso côncavo do Canto Circular) gerado em '{prefabPath}'!");
    }

    private static float SmoothStep01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private static float WallYFromDist(float d)
    {
        const float bevelW = 0.50f;
        const float wallH = 0.85f;
        if (d <= 0f) return 0f;
        if (d >= bevelW) return wallH;
        return wallH * SmoothStep01(d / bevelW);
    }

    /// <summary>
    /// Constrói Tile_10_Canto_Concavo v2 (C1-tangente com Tile_04_Canto_Circular e Tile_02_Borda_Reta — 0.000m de degrau!):
    ///   • Arco centrado em C = (+3.0, +3.0):
    ///       - r <= 6.00m : platô de parede (+0.85m) cobrindo integralmente as bordas N (+3) e E (+3).
    ///       - 6.00..6.50m: bevel curvo suave de 48 segmentos descendo até Y=0.00m. Nas pontas (phi=0 e phi=90°)
    ///                      casa com 0.000000m de erro exatamente com o bevel de 0.50m do Tile_04 e Tile_02!
    ///       - r >= 6.50m : piso plano (Y=0.00m) estritamente dentro de [-3, +3]^2 (zero Z-fighting com vizinhos!).
    /// </summary>
    private static Mesh BuildConcaveCornerMesh()
    {
        const float half = 3.0f;
        const float wallR = 6.00f;
        const float floorR = 6.50f;
        const float wallH = 0.85f;
        const float botY = -0.80f;
        const int baseSegs = 48;

        var verts = new List<Vector3>(8000);
        var uvs = new List<Vector2>(8000);
        var tris0 = new List<int>(4000); // M_Biome6x6_Piso
        var tris1 = new List<int>(6000); // M_Biome6x6_Parede
        var tris2 = new List<int>(2000); // M_Biome6x6_Lateral

        var smoothWeld = new Dictionary<(int, int, int), int>(4096);

        int AddVert(Vector3 p, bool weldSmooth)
        {
            if (weldSmooth)
            {
                var key = (Mathf.RoundToInt(p.x * 2000f), Mathf.RoundToInt(p.y * 2000f), Mathf.RoundToInt(p.z * 2000f));
                if (smoothWeld.TryGetValue(key, out int existing))
                    return existing;
                int wIdx = verts.Count;
                verts.Add(p);
                uvs.Add(new Vector2((p.x + half) / TILE_SIZE, (p.z + half) / TILE_SIZE));
                smoothWeld[key] = wIdx;
                return wIdx;
            }
            int idx = verts.Count;
            verts.Add(p);
            uvs.Add(new Vector2((p.x + half) / TILE_SIZE, (p.z + half) / TILE_SIZE));
            return idx;
        }

        void AddQuad(List<int> sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            bool smooth = ReferenceEquals(sub, tris1);
            int ia = AddVert(a, smooth), ib = AddVert(b, smooth), ic = AddVert(c, smooth), id = AddVert(d, smooth);
            sub.Add(ia); sub.Add(ib); sub.Add(ic);
            sub.Add(ia); sub.Add(ic); sub.Add(id);
        }

        void AddTri(List<int> sub, Vector3 a, Vector3 b, Vector3 c)
        {
            bool smooth = ReferenceEquals(sub, tris1);
            int ia = AddVert(a, smooth), ib = AddVert(b, smooth), ic = AddVert(c, smooth);
            sub.Add(ia); sub.Add(ib); sub.Add(ic);
        }

        // Lista de ângulos phi in [0, pi/2] incluindo os ângulos exatos de interseção r=6.50 com a caixa x=-3 e z=-3
        // (phi0 = acos(6.0/6.5) ≈ 22.62°, phi1 = 90° - phi0 ≈ 67.38°) para zero T-junction no piso SW!
        float phi0 = Mathf.Acos(wallR / floorR);
        float phi1 = (Mathf.PI * 0.5f) - phi0;
        var angles = new List<float>(baseSegs + 3);
        for (int i = 0; i <= baseSegs; i++)
            angles.Add((Mathf.PI * 0.5f) * (i / (float)baseSegs));
        angles.Add(phi0);
        angles.Add(phi1);
        angles.Sort();
        // Remove duplicatas muito próximas
        var uniqueAngles = new List<float>(angles.Count);
        foreach (float a in angles)
        {
            if (uniqueAngles.Count == 0 || Mathf.Abs(a - uniqueAngles[uniqueAngles.Count - 1]) > 0.0005f)
                uniqueAngles.Add(a);
        }
        int nAng = uniqueAngles.Count - 1;

        // Paradas radiais a partir de C = (+3.0, +3.0)
        var radialStops = new List<float>();
        // Platô de parede plano (r = 0..6.00m)
        for (int i = 1; i <= 12; i++) radialStops.Add(i * 0.50f);
        // Bevel super suave (r = 6.00..6.50m em 8 anéis de 6.25cm!)
        for (int i = 1; i <= 8; i++) radialStops.Add(wallR + i * (0.50f / 8f));
        int bevelEndRing = radialStops.Count; // r = 6.50m (Y = 0.00m exato)
        const int outerFloorRings = 5;
        int totalRings = bevelEndRing + outerFloorRings;

        Vector3[,] polar = new Vector3[totalRings + 1, nAng + 1];
        Vector3 centerPt = new Vector3(half, wallH, half);
        for (int ia = 0; ia <= nAng; ia++) polar[0, ia] = centerPt;

        for (int ia = 0; ia <= nAng; ia++)
        {
            float phi = uniqueAngles[ia];
            float cp = Mathf.Cos(phi);
            float sp = Mathf.Sin(phi);
            float rBox = TILE_SIZE / Mathf.Max(cp, sp); // distância de (+3,+3) até x=-3 ou z=-3

            for (int ir = 1; ir <= totalRings; ir++)
            {
                float r;
                if (ir <= bevelEndRing)
                {
                    r = radialStops[ir - 1];
                }
                else
                {
                    float t = (ir - bevelEndRing) / (float)outerFloorRings;
                    float rTarget = Mathf.Max(floorR, rBox);
                    r = Mathf.Lerp(floorR, rTarget, t);
                }

                float px = half - r * cp;
                float pz = half - r * sp;
                float py = WallYFromDist(floorR - r);
                polar[ir, ia] = new Vector3(px, py, pz);
            }
        }

        // Constrói o leque central + anéis de parede/bevel + piso SW (Unity Left-Handed: normal +Y -> (a, d, c, b))
        for (int ia = 0; ia < nAng; ia++)
        {
            AddTri(tris1, polar[0, ia], polar[1, ia + 1], polar[1, ia]);

            float midPhi = 0.5f * (uniqueAngles[ia] + uniqueAngles[ia + 1]);
            bool hasSwFloor = (midPhi > phi0 + 0.0001f) && (midPhi < phi1 - 0.0001f);

            for (int ir = 1; ir < totalRings; ir++)
            {
                // Fora da zona de piso SW (onde o bevel de 0.50m passa ligeiramente de x=-3 ou z=-3),
                // paramos exatamente em r = 6.50m (Y=0.00) -> ZERO quad plano sobrepondo o vizinho!
                if (ir >= bevelEndRing && !hasSwFloor) continue;

                Vector3 a = polar[ir, ia];
                Vector3 b = polar[ir + 1, ia];
                Vector3 c = polar[ir + 1, ia + 1];
                Vector3 d = polar[ir, ia + 1];

                bool isWallOrBevel = (ir < bevelEndRing);
                AddQuad(isWallOrBevel ? tris1 : tris0, a, d, c, b);
            }
        }

        // Fechamento sólido do bloco 6x6 (fundo Y = -0.80m + saias laterais -> M_Biome6x6_Lateral)
        // Fundo (normal -Y)
        AddQuad(tris2,
            new Vector3(-half, botY, -half),
            new Vector3( half, botY, -half),
            new Vector3( half, botY,  half),
            new Vector3(-half, botY,  half));

        // Saia Norte (z = +3, x in [-3..+3], normal +Z): toda em +0.85m
        AddQuad(tris2,
            new Vector3( half, wallH, half),
            new Vector3(-half, wallH, half),
            new Vector3(-half, botY,  half),
            new Vector3( half, botY,  half));

        // Saia Leste (x = +3, z in [-3..+3], normal +X): toda em +0.85m
        AddQuad(tris2,
            new Vector3(half, wallH, -half),
            new Vector3(half, wallH,  half),
            new Vector3(half, botY,   half),
            new Vector3(half, botY,  -half));

        // Saia Oeste (x = -3, normal -X): piso SW (z in [-3..+0.5]) + curva subindo até +0.85m em z=+3
        float swEdgeLimit = half - Mathf.Sqrt(floorR * floorR - wallR * wallR); // +0.50m
        AddQuad(tris2,
            new Vector3(-half, 0f,   swEdgeLimit),
            new Vector3(-half, 0f,  -half),
            new Vector3(-half, botY, -half),
            new Vector3(-half, botY, swEdgeLimit));
        const int skirtSteps = 8;
        for (int i = 0; i < skirtSteps; i++)
        {
            float z0 = Mathf.Lerp(swEdgeLimit, half, i / (float)skirtSteps);
            float z1 = Mathf.Lerp(swEdgeLimit, half, (i + 1) / (float)skirtSteps);
            float y0 = WallYFromDist(floorR - Mathf.Sqrt(wallR * wallR + (half - z0) * (half - z0)));
            float y1 = WallYFromDist(floorR - Mathf.Sqrt(wallR * wallR + (half - z1) * (half - z1)));
            AddQuad(tris2,
                new Vector3(-half, y1, z1),
                new Vector3(-half, y0, z0),
                new Vector3(-half, botY, z0),
                new Vector3(-half, botY, z1));
        }

        // Saia Sul (z = -3, normal -Z): piso SW (x in [-3..+0.5]) + curva subindo até +0.85m em x=+3
        AddQuad(tris2,
            new Vector3(-half,       0f,   -half),
            new Vector3(swEdgeLimit, 0f,   -half),
            new Vector3(swEdgeLimit, botY, -half),
            new Vector3(-half,       botY, -half));
        for (int i = 0; i < skirtSteps; i++)
        {
            float x0 = Mathf.Lerp(swEdgeLimit, half, i / (float)skirtSteps);
            float x1 = Mathf.Lerp(swEdgeLimit, half, (i + 1) / (float)skirtSteps);
            float y0 = WallYFromDist(floorR - Mathf.Sqrt((half - x0) * (half - x0) + wallR * wallR));
            float y1 = WallYFromDist(floorR - Mathf.Sqrt((half - x1) * (half - x1) + wallR * wallR));
            AddQuad(tris2,
                new Vector3(x0, y0, -half),
                new Vector3(x1, y1, -half),
                new Vector3(x1, botY, -half),
                new Vector3(x0, botY, -half));
        }

        Mesh m = new Mesh();
        m.name = "Tile_10_Canto_Concavo_Mesh";
        m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.subMeshCount = 3;
        m.SetTriangles(tris0, 0);
        m.SetTriangles(tris1, 1);
        m.SetTriangles(tris2, 2);
        m.RecalculateNormals();
        m.RecalculateTangents();
        m.RecalculateBounds();
        return m;
    }
}
