using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ferramenta de Editor para substituir MeshColliders irregulares (gerados por IA) em prefabs de salas
/// por BoxColliders limpos (chão perfeitamente plano + paredes verticais de 90°), preservando aberturas de portas.
///
/// Menu: Tools > LeavingPlerotus > Room Clean Colliders...
/// </summary>
public class RoomCleanColliderGenerator : EditorWindow
{
    private const string DefaultMapFolder = "Assets/_Project/Enviroment/Map";
    private const string CleanContainerName = "CleanColliders";

    private class RoomEntry
    {
        public string assetPath;
        public string name;
        public int enabledMeshColliders;
        public int totalMeshColliders;
        public int solidBoxColliders;
        public bool hasCleanContainer;
        public bool hasLegacyCollidersObj;
        public int connectionPoints;
    }

    private readonly List<RoomEntry> roomEntries = new List<RoomEntry>();
    private Vector2 scrollPos;

    // Parâmetros de amostragem 2D
    private float cellSize = 0.5f;
    private float floorThickness = 0.6f;
    private float wallHeight = 5.0f;
    private float minFloorNormalY = 0.72f;
    private float maxFloorHeightDeviation = 0.55f;
    private float doorwayClearRadius = 2.6f;

    [MenuItem("Tools/LeavingPlerotus/Room Clean Colliders...")]
    public static void OpenWindow()
    {
        RoomCleanColliderGenerator win = GetWindow<RoomCleanColliderGenerator>("Room Clean Colliders");
        win.minSize = new Vector2(680f, 440f);
        win.RefreshRoomList();
        win.Show();
    }

    private void OnEnable()
    {
        RefreshRoomList();
    }

    private void RefreshRoomList()
    {
        roomEntries.Clear();
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { DefaultMapFolder });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            // Filtra apenas prefabs de sala/transição/boss (ignora VFX, projéteis, barreiras isoladas)
            bool isRoomLike = prefab.GetComponentInChildren<ConnectionPoint>(true) != null
                              || prefab.GetComponentInChildren<RoomController>(true) != null
                              || prefab.name.ToLower().Contains("room")
                              || prefab.name.ToLower().Contains("way")
                              || prefab.name.ToLower().Contains("circular")
                              || prefab.name.ToLower().Contains("deadend")
                              || prefab.name.ToLower().Contains("transition");
            if (!isRoomLike) continue;

            MeshCollider[] meshCols = prefab.GetComponentsInChildren<MeshCollider>(true);
            int enabledMc = 0;
            for (int i = 0; i < meshCols.Length; i++)
            {
                if (meshCols[i] != null && meshCols[i].enabled && !meshCols[i].isTrigger)
                    enabledMc++;
            }

            BoxCollider[] boxCols = prefab.GetComponentsInChildren<BoxCollider>(true);
            int solidBoxes = 0;
            for (int i = 0; i < boxCols.Length; i++)
            {
                if (boxCols[i] != null && boxCols[i].enabled && !boxCols[i].isTrigger &&
                    boxCols[i].GetComponentInParent<RoomBarrier>() == null)
                    solidBoxes++;
            }

            roomEntries.Add(new RoomEntry
            {
                assetPath = path,
                name = prefab.name,
                enabledMeshColliders = enabledMc,
                totalMeshColliders = meshCols.Length,
                solidBoxColliders = solidBoxes,
                hasCleanContainer = prefab.transform.Find(CleanContainerName) != null,
                hasLegacyCollidersObj = prefab.transform.Find("Colliders") != null,
                connectionPoints = prefab.GetComponentsInChildren<ConnectionPoint>(true).Length
            });
        }

        roomEntries.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Gerador de Colliders Limpos (Chão Plano + Paredes 90°)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Substitui MeshColliders orgânicos de IA por BoxColliders planos de chão e paredes verticais de 90°.\n" +
            "• Não apaga a malha visual nem o MeshCollider original (apenas desativa m_Enabled = false).\n" +
            "• Preserva automaticamente as aberturas ao redor de todos os ConnectionPoints.\n" +
            "• Totalmente reversível pelo botão 'Restaurar'.",
            MessageType.Info);

        EditorGUILayout.BeginVertical("box");
        EditorGUILayout.LabelField("Parâmetros de Geração", EditorStyles.boldLabel);
        cellSize = EditorGUILayout.Slider("Resolução da Grade (m)", cellSize, 0.25f, 1.0f);
        wallHeight = EditorGUILayout.Slider("Altura das Paredes 90° (m)", wallHeight, 3.0f, 8.0f);
        minFloorNormalY = EditorGUILayout.Slider("Normal Y mínima de Chão", minFloorNormalY, 0.55f, 0.92f);
        maxFloorHeightDeviation = EditorGUILayout.Slider("Tolerância de Altura do Chão (m)", maxFloorHeightDeviation, 0.25f, 1.2f);
        doorwayClearRadius = EditorGUILayout.Slider("Raio Livre nas Portas (m)", doorwayClearRadius, 1.5f, 4.5f);
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(4);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Atualizar Lista", GUILayout.Height(26)))
        {
            RefreshRoomList();
        }
        if (GUILayout.Button("Desativar MeshColliders Redundantes (salas com 'Colliders')", GUILayout.Height(26)))
        {
            DisableRedundantOnAllLegacyRooms();
        }
        if (GUILayout.Button("Gerar CleanColliders em TODAS pendentes", GUILayout.Height(26)))
        {
            if (EditorUtility.DisplayDialog(
                "Gerar CleanColliders em lote",
                "Gerar BoxColliders limpos (chão plano + paredes 90°) para todas as salas que ainda usam MeshCollider ativo (sem container 'Colliders')?",
                "Gerar", "Cancelar"))
            {
                GenerateForAllPendingRooms();
            }
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6);
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
        foreach (RoomEntry entry in roomEntries)
        {
            EditorGUILayout.BeginHorizontal("box");

            string status = entry.hasCleanContainer
                ? "[CLEAN OK]"
                : (entry.hasLegacyCollidersObj && entry.enabledMeshColliders == 0
                    ? "[BOXES OK]"
                    : (entry.enabledMeshColliders > 0 ? "[MESH ATIVO]" : "[SEM MESH]"));

            EditorGUILayout.LabelField($"{status}  {entry.name}", EditorStyles.boldLabel, GUILayout.Width(250));
            EditorGUILayout.LabelField($"MeshCol: {entry.enabledMeshColliders}/{entry.totalMeshColliders} | Boxes: {entry.solidBoxColliders} | Portas: {entry.connectionPoints}", GUILayout.Width(235));

            if (GUILayout.Button("Gerar Clean", GUILayout.Width(86)))
            {
                GenerateCleanCollidersForPrefab(entry.assetPath);
                RefreshRoomList();
                GUIUtility.ExitGUI();
            }

            GUI.enabled = entry.hasCleanContainer || entry.totalMeshColliders > entry.enabledMeshColliders;
            if (GUILayout.Button("Restaurar", GUILayout.Width(72)))
            {
                RestoreOriginalMeshColliders(entry.assetPath);
                RefreshRoomList();
                GUIUtility.ExitGUI();
            }
            GUI.enabled = true;

            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();
    }

    private void DisableRedundantOnAllLegacyRooms()
    {
        int totalDisabled = 0;
        int roomsTouched = 0;

        foreach (RoomEntry entry in roomEntries)
        {
            if (!entry.hasLegacyCollidersObj || entry.enabledMeshColliders == 0) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(entry.assetPath);
            try
            {
                Transform legacy = root.transform.Find("Colliders");
                if (legacy == null) continue;

                int disabledHere = 0;
                MeshCollider[] meshCols = root.GetComponentsInChildren<MeshCollider>(true);
                for (int i = 0; i < meshCols.Length; i++)
                {
                    MeshCollider mc = meshCols[i];
                    if (mc == null || !mc.enabled || mc.isTrigger) continue;
                    if (mc.transform.IsChildOf(legacy)) continue;
                    if (mc.GetComponentInParent<RoomBarrier>() != null) continue;
                    mc.enabled = false;
                    disabledHere++;
                }

                if (disabledHere > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, entry.assetPath);
                    totalDisabled += disabledHere;
                    roomsTouched++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        AssetDatabase.SaveAssets();
        RefreshRoomList();
        Debug.Log($"[RoomCleanColliderGenerator] ✅ {totalDisabled} MeshCollider(s) redundante(s) desativado(s) em {roomsTouched} sala(s).");
    }

    private void GenerateForAllPendingRooms()
    {
        int count = 0;
        List<string> paths = new List<string>();
        foreach (RoomEntry entry in roomEntries)
        {
            if (entry.enabledMeshColliders > 0 && !entry.hasLegacyCollidersObj)
                paths.Add(entry.assetPath);
        }

        foreach (string path in paths)
        {
            if (GenerateCleanCollidersForPrefab(path))
                count++;
        }

        AssetDatabase.SaveAssets();
        RefreshRoomList();
        Debug.Log($"[RoomCleanColliderGenerator] ✅ CleanColliders gerados em {count}/{paths.Count} sala(s).");
    }

    private void RestoreOriginalMeshColliders(string assetPath)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(assetPath);
        try
        {
            Transform clean = root.transform.Find(CleanContainerName);
            if (clean != null)
            {
                DestroyImmediate(clean.gameObject);
            }

            MeshCollider[] meshCols = root.GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < meshCols.Length; i++)
            {
                if (meshCols[i] != null && !meshCols[i].isTrigger)
                    meshCols[i].enabled = true;
            }

            PrefabUtility.SaveAsPrefabAsset(root, assetPath);
            Debug.Log($"[RoomCleanColliderGenerator] ↩ Restaurados MeshColliders originais em {root.name}.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private bool GenerateCleanCollidersForPrefab(string assetPath)
    {
        GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefabAsset == null) return false;

        // 1. Instancia em cena de preview isolada com PhysicsScene própria para amostrar o MeshCollider com precisão
        Scene previewScene = EditorSceneManager.NewPreviewScene();
        GameObject previewInstance = null;
        try
        {
            previewInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset, previewScene);
            previewInstance.transform.position = Vector3.zero;
            previewInstance.transform.rotation = prefabAsset.transform.rotation;

            // Remove CleanColliders anterior se existir na instância de amostra e liga os MeshColliders para ler a malha real
            Transform oldClean = previewInstance.transform.Find(CleanContainerName);
            if (oldClean != null) DestroyImmediate(oldClean.gameObject);

            List<MeshCollider> sampleMeshes = new List<MeshCollider>();
            foreach (MeshCollider mc in previewInstance.GetComponentsInChildren<MeshCollider>(true))
            {
                if (mc == null || mc.isTrigger || mc.sharedMesh == null) continue;
                if (mc.GetComponentInParent<RoomBarrier>() != null) continue;
                mc.enabled = true;
                sampleMeshes.Add(mc);
            }

            if (sampleMeshes.Count == 0)
            {
                Debug.LogWarning($"[RoomCleanColliderGenerator] '{prefabAsset.name}' não possui MeshCollider sólido para amostrar.");
                return false;
            }

            // Desliga triggers e barreiras para não interferirem na amostragem
            foreach (Collider c in previewInstance.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger || c.GetComponentInParent<RoomBarrier>() != null)
                    c.enabled = false;
            }

            PhysicsScene physScene = previewScene.GetPhysicsScene();
            Physics.SyncTransforms();

            Bounds totalBounds = sampleMeshes[0].bounds;
            for (int i = 1; i < sampleMeshes.Count; i++)
                totalBounds.Encapsulate(sampleMeshes[i].bounds);

            // Coleta ConnectionPoints para preservar vãos das portas
            List<Vector3> doorWorldPositions = new List<Vector3>();
            List<float> doorFloorYs = new List<float>();
            foreach (ConnectionPoint cp in previewInstance.GetComponentsInChildren<ConnectionPoint>(true))
            {
                doorWorldPositions.Add(cp.transform.position);
                doorFloorYs.Add(cp.transform.position.y - cp.floorOffset);
            }

            int nx = Mathf.Clamp(Mathf.CeilToInt(totalBounds.size.x / cellSize), 4, 240);
            int nz = Mathf.Clamp(Mathf.CeilToInt(totalBounds.size.z / cellSize), 4, 240);
            float originX = totalBounds.min.x;
            float originZ = totalBounds.min.z;
            float rayTopY = totalBounds.max.y + 5f;
            float rayDist = totalBounds.size.y + 12f;

            // Passo A: Amostra todas as células e descobre a altura dominante do piso (mediana)
            bool[,] hasHit = new bool[nx, nz];
            float[,] hitY = new float[nx, nz];
            float[,] hitNormalY = new float[nx, nz];
            List<float> floorYSamples = new List<float>();

            for (int ix = 0; ix < nx; ix++)
            {
                float wx = originX + (ix + 0.5f) * cellSize;
                for (int iz = 0; iz < nz; iz++)
                {
                    float wz = originZ + (iz + 0.5f) * cellSize;
                    if (physScene.Raycast(new Vector3(wx, rayTopY, wz), Vector3.down, out RaycastHit hit, rayDist, ~0, QueryTriggerInteraction.Ignore))
                    {
                        hasHit[ix, iz] = true;
                        hitY[ix, iz] = hit.point.y;
                        hitNormalY[ix, iz] = hit.normal.y;
                        if (hit.normal.y >= minFloorNormalY)
                            floorYSamples.Add(hit.point.y);
                    }
                }
            }

            if (floorYSamples.Count == 0)
            {
                Debug.LogWarning($"[RoomCleanColliderGenerator] Nenhuma célula de piso walkable encontrada em '{prefabAsset.name}'.");
                return false;
            }

            floorYSamples.Sort();
            float floorY = floorYSamples[floorYSamples.Count / 2];
            if (doorFloorYs.Count > 0)
            {
                doorFloorYs.Sort();
                float doorMedianY = doorFloorYs[doorFloorYs.Count / 2];
                if (Mathf.Abs(doorMedianY - floorY) <= 0.6f)
                    floorY = doorMedianY;
            }

            // Passo B: Classifica cada célula como Chão Walkable ou Parede
            bool[,] isFloor = new bool[nx, nz];
            bool[,] isWall = new bool[nx, nz];

            for (int ix = 0; ix < nx; ix++)
            {
                float wx = originX + (ix + 0.5f) * cellSize;
                for (int iz = 0; iz < nz; iz++)
                {
                    if (!hasHit[ix, iz]) continue;
                    float wz = originZ + (iz + 0.5f) * cellSize;

                    bool nearDoor = IsNearAnyDoor(wx, wz, doorWorldPositions, doorwayClearRadius);
                    bool flatEnough = hitNormalY[ix, iz] >= minFloorNormalY && Mathf.Abs(hitY[ix, iz] - floorY) <= maxFloorHeightDeviation;

                    if (flatEnough || nearDoor)
                    {
                        isFloor[ix, iz] = true;
                    }
                    else if (hitY[ix, iz] > floorY + 0.25f || hitNormalY[ix, iz] < minFloorNormalY)
                    {
                        isWall[ix, iz] = true;
                    }
                }
            }

            // Mantém apenas células de parede adjacentes ao piso (contorno interno + pilares reais, sem blocos inúteis fora)
            bool[,] borderWall = new bool[nx, nz];
            for (int ix = 0; ix < nx; ix++)
            {
                float wx = originX + (ix + 0.5f) * cellSize;
                for (int iz = 0; iz < nz; iz++)
                {
                    if (!isWall[ix, iz]) continue;
                    float wz = originZ + (iz + 0.5f) * cellSize;
                    if (IsNearAnyDoor(wx, wz, doorWorldPositions, doorwayClearRadius)) continue;

                    if (HasAdjacentFloor(isFloor, ix, iz, nx, nz, radiusCells: 2))
                        borderWall[ix, iz] = true;
                }
            }

            // Passo C: Greedy meshing 2D para gerar o mínimo de BoxColliders limpos
            List<RectInt> floorRects = GreedyMergeGrid(isFloor, nx, nz);
            List<RectInt> wallRects = GreedyMergeGrid(borderWall, nx, nz);

            // Passo D: Salva no prefab real
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(assetPath);
            try
            {
                Transform existing = prefabRoot.transform.Find(CleanContainerName);
                if (existing != null) DestroyImmediate(existing.gameObject);

                GameObject cleanGo = new GameObject(CleanContainerName);
                cleanGo.transform.SetParent(prefabRoot.transform, false);
                cleanGo.transform.position = Vector3.zero;
                cleanGo.transform.rotation = Quaternion.identity;

                // Compensa qualquer escala herdada do root (ex.: FBX importado com escala 100)
                Vector3 lossy = cleanGo.transform.lossyScale;
                Vector3 invScale = new Vector3(
                    Mathf.Approximately(lossy.x, 0f) ? 1f : 1f / Mathf.Abs(lossy.x),
                    Mathf.Approximately(lossy.y, 0f) ? 1f : 1f / Mathf.Abs(lossy.y),
                    Mathf.Approximately(lossy.z, 0f) ? 1f : 1f / Mathf.Abs(lossy.z)
                );
                Matrix4x4 worldToLocal = cleanGo.transform.worldToLocalMatrix;

                // Cria BoxColliders planos de chão (superfície superior exatamente em floorY)
                for (int i = 0; i < floorRects.Count; i++)
                {
                    RectInt r = floorRects[i];
                    Vector3 worldCenter = new Vector3(
                        originX + (r.x + r.width * 0.5f) * cellSize,
                        floorY - floorThickness * 0.5f,
                        originZ + (r.y + r.height * 0.5f) * cellSize
                    );
                    Vector3 worldSize = new Vector3(r.width * cellSize, floorThickness, r.height * cellSize);

                    BoxCollider bc = cleanGo.AddComponent<BoxCollider>();
                    bc.center = worldToLocal.MultiplyPoint3x4(worldCenter);
                    bc.size = Vector3.Scale(worldSize, invScale);
                }

                // Cria BoxColliders verticais 90° de parede (começam abaixo do floorY e sobem wallHeight)
                for (int i = 0; i < wallRects.Count; i++)
                {
                    RectInt r = wallRects[i];
                    Vector3 worldCenter = new Vector3(
                        originX + (r.x + r.width * 0.5f) * cellSize,
                        floorY + wallHeight * 0.5f - 0.2f,
                        originZ + (r.y + r.height * 0.5f) * cellSize
                    );
                    Vector3 worldSize = new Vector3(r.width * cellSize, wallHeight, r.height * cellSize);

                    BoxCollider bc = cleanGo.AddComponent<BoxCollider>();
                    bc.center = worldToLocal.MultiplyPoint3x4(worldCenter);
                    bc.size = Vector3.Scale(worldSize, invScale);
                }

                // Desativa os MeshColliders irregulares originais (sem destruir)
                foreach (MeshCollider mc in prefabRoot.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (mc == null || mc.isTrigger) continue;
                    if (mc.GetComponentInParent<RoomBarrier>() != null) continue;
                    mc.enabled = false;
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, assetPath);
                Debug.Log($"[RoomCleanColliderGenerator] ✅ '{prefabRoot.name}': {floorRects.Count} piso(s) plano(s) + {wallRects.Count} parede(s) 90° gerados (floorY={floorY:F2}m).");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }
        finally
        {
            if (previewInstance != null) DestroyImmediate(previewInstance);
            EditorSceneManager.ClosePreviewScene(previewScene);
        }
    }

    private static bool IsNearAnyDoor(float wx, float wz, List<Vector3> doors, float radius)
    {
        float rSqr = radius * radius;
        for (int i = 0; i < doors.Count; i++)
        {
            float dx = wx - doors[i].x;
            float dz = wz - doors[i].z;
            if (dx * dx + dz * dz <= rSqr) return true;
        }
        return false;
    }

    private static bool HasAdjacentFloor(bool[,] floor, int ix, int iz, int nx, int nz, int radiusCells)
    {
        for (int dx = -radiusCells; dx <= radiusCells; dx++)
        {
            int x = ix + dx;
            if (x < 0 || x >= nx) continue;
            for (int dz = -radiusCells; dz <= radiusCells; dz++)
            {
                int z = iz + dz;
                if (z < 0 || z >= nz) continue;
                if (floor[x, z]) return true;
            }
        }
        return false;
    }

    private static List<RectInt> GreedyMergeGrid(bool[,] grid, int nx, int nz)
    {
        bool[,] visited = new bool[nx, nz];
        List<RectInt> rects = new List<RectInt>();

        for (int x = 0; x < nx; x++)
        {
            for (int z = 0; z < nz; z++)
            {
                if (!grid[x, z] || visited[x, z]) continue;

                int w = 1;
                while (x + w < nx && grid[x + w, z] && !visited[x + w, z]) w++;

                int h = 1;
                bool canExpand = true;
                while (z + h < nz && canExpand)
                {
                    for (int k = 0; k < w; k++)
                    {
                        if (!grid[x + k, z + h] || visited[x + k, z + h])
                        {
                            canExpand = false;
                            break;
                        }
                    }
                    if (canExpand) h++;
                }

                for (int dx = 0; dx < w; dx++)
                    for (int dz = 0; dz < h; dz++)
                        visited[x + dx, z + dz] = true;

                rects.Add(new RectInt(x, z, w, h));
            }
        }

        return rects;
    }
}
