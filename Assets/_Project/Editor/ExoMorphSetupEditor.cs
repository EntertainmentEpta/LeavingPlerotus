using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Utilitário de Editor para gerar o prefab modular do EXO-MORPH em Items_and_Crafting e posicionar uma amostra na cena aberta.
/// </summary>
public static class ExoMorphSetupEditor
{
    private const string FolderPath = "Assets/_Project/Items_and_Crafting/ExoMorph";
    private const string PrefabPath = FolderPath + "/ExoMorph.prefab";
    private const string RackResourcesFolder = "Assets/_Project/Props/WeaponRack/Resources";
    private const string RackPrefabPath = RackResourcesFolder + "/ExoMorph.prefab";

    [MenuItem("Tools/EXO-MORPH/Sincronizar Prefab para WeaponRack (Resources)")]
    public static void SyncPrefabToWeaponRackResources()
    {
        if (!AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath))
        {
            Debug.LogError($"[ExoMorphSetupEditor] Prefab original não encontrado em '{PrefabPath}'.");
            return;
        }

        EnsureFolder(RackResourcesFolder);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(RackPrefabPath) != null)
        {
            AssetDatabase.DeleteAsset(RackPrefabPath);
        }

        AssetDatabase.CopyAsset(PrefabPath, RackPrefabPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[ExoMorphSetupEditor] Prefab copiado com sucesso para '{RackPrefabPath}'.");
    }

    [MenuItem("Tools/EXO-MORPH/Criar Prefab e Colocar Amostra na Cena")]
    public static void CreatePrefabAndPlaceSampleInScene()
    {
        EnsureFolder(FolderPath);

        Material frameMat = GetOrCreateMaterial(FolderPath + "/ExoMorph_Frame.mat", new Color(0.18f, 0.20f, 0.24f, 1f), false);
        Material jointMat = GetOrCreateMaterial(FolderPath + "/ExoMorph_Joint.mat", new Color(0.32f, 0.36f, 0.42f, 1f), false);
        Material tipMat   = GetOrCreateMaterial(FolderPath + "/ExoMorph_Tip.mat",   new Color(0.20f, 0.95f, 1.00f, 1f), true);

        GameObject root = new GameObject("ExoMorph");

        WeaponOffset offset = root.AddComponent<WeaponOffset>();
        offset.weaponType = WeaponType.ExoMorph;
        offset.isStowedOnBack = true;
        offset.disableEditorLiveHandSnap = true;
        offset.stowedBackPosition = new Vector3(0f, 0.08f, -0.22f);
        offset.stowedBackRotation = Vector3.zero;

        ExoMorphWeapon weapon = root.AddComponent<ExoMorphWeapon>();

        // Mochila central
        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
        core.name = "BackpackCore";
        core.transform.SetParent(root.transform, false);
        core.transform.localPosition = Vector3.zero;
        core.transform.localScale = new Vector3(0.38f, 0.48f, 0.22f);
        core.GetComponent<Renderer>().sharedMaterial = frameMat;
        Object.DestroyImmediate(core.GetComponent<Collider>());
        weapon.backpackCore = core.transform;

        // 4 braços articulados (afastados lateralmente para não atravessar o tronco/quadril do jogador)
        weapon.upperRightPivot = CreateArm(root.transform, "UpperRightArm", new Vector3(0.48f, 0.30f, 0.12f), frameMat, jointMat, tipMat);
        weapon.upperLeftPivot  = CreateArm(root.transform, "UpperLeftArm",  new Vector3(-0.48f, 0.30f, 0.12f), frameMat, jointMat, tipMat);
        weapon.lowerRightPivot = CreateArm(root.transform, "LowerRightArm", new Vector3(0.46f, -0.08f, 0.14f), frameMat, jointMat, tipMat);
        weapon.lowerLeftPivot  = CreateArm(root.transform, "LowerLeftArm",  new Vector3(-0.46f, -0.08f, 0.14f), frameMat, jointMat, tipMat);

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);

        // Posiciona amostra na cena aberta (ex: EnemyTestScene) perto do jogador
        PlaceSampleNearPlayer(savedPrefab);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[ExoMorphSetupEditor] Prefab criado em '{PrefabPath}' e amostra posicionada na cena.");
    }

    private static void PlaceSampleNearPlayer(GameObject prefab)
    {
        if (prefab == null) return;

        ExoMorphWeapon existing = Object.FindFirstObjectByType<ExoMorphWeapon>();
        if (existing != null && !existing.IsEquipped)
        {
            Selection.activeGameObject = existing.gameObject;
            return;
        }

        GameObject sample = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        sample.name = "ExoMorph_Sample";

        Player_WeaponManager wm = Object.FindFirstObjectByType<Player_WeaponManager>();
        if (wm != null)
        {
            Vector3 spawnPos = wm.transform.position + wm.transform.forward * 2.5f + Vector3.up * 1.0f;
            sample.transform.position = spawnPos;
        }
        else
        {
            sample.transform.position = new Vector3(0f, 1.0f, 2.5f);
        }

        Undo.RegisterCreatedObjectUndo(sample, "Place ExoMorph Sample");
        EditorSceneManager.MarkSceneDirty(sample.scene);
        Selection.activeGameObject = sample;
    }

    private static Transform CreateArm(Transform parent, string name, Vector3 localPos, Material frameMat, Material jointMat, Material tipMat)
    {
        GameObject pivot = new GameObject(name);
        pivot.transform.SetParent(parent, false);
        pivot.transform.localPosition = localPos;

        GameObject shoulder = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shoulder.name = "ShoulderJoint";
        shoulder.transform.SetParent(pivot.transform, false);
        shoulder.transform.localScale = new Vector3(0.13f, 0.13f, 0.13f);
        shoulder.GetComponent<Renderer>().sharedMaterial = jointMat;
        Object.DestroyImmediate(shoulder.GetComponent<Collider>());

        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shaft.name = "HydraulicShaft";
        shaft.transform.SetParent(pivot.transform, false);
        shaft.transform.localPosition = new Vector3(0f, 0f, 0.34f);
        shaft.transform.localScale = new Vector3(0.08f, 0.08f, 0.62f);
        shaft.GetComponent<Renderer>().sharedMaterial = frameMat;
        Object.DestroyImmediate(shaft.GetComponent<Collider>());

        GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tip.name = "PierceTip";
        tip.transform.SetParent(pivot.transform, false);
        tip.transform.localPosition = new Vector3(0f, 0f, 0.78f);
        tip.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        tip.transform.localScale = new Vector3(0.07f, 0.07f, 0.34f);
        tip.GetComponent<Renderer>().sharedMaterial = tipMat;
        Object.DestroyImmediate(tip.GetComponent<Collider>());

        return pivot.transform;
    }

    private static Material GetOrCreateMaterial(string path, Color color, bool emissive)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        if (emissive)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 1.8f);
        }

        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static void EnsureFolder(string targetPath)
    {
        string[] parts = targetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
