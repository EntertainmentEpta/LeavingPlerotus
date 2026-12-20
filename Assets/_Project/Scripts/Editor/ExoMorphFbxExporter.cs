#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Formats.Fbx.Exporter;
using UnityEngine;

/// <summary>
/// Exporta o protótipo visual articulado multi-eixo do EXO-MORPH em FBX Binário (compatível com Blender),
/// preservando todos os pivôs dos eixos (ShoulderAxis, ElbowAxis, ForearmSlide, WristAxis, PierceTip e Pinças).
/// </summary>
public static class ExoMorphFbxExporter
{
    private const string DefaultPrefabPath = "Assets/_Project/Items_and_Crafting/ExoMorph/ExoMorph.prefab";
    private const string DefaultOutputFolder = "Assets/_Project/Items_and_Crafting/ExoMorph";

    [MenuItem("Tools/Plerotus/Armas/EXO-MORPH — Exportar FBX (Pose Aranha)", false, 40)]
    public static void ExportSpiderPoseFbx()
    {
        ExportExoMorphFbx(neutralRigPose: false, defaultFileName: "ExoMorph_Prototype_SpiderPose.fbx");
    }

    [MenuItem("Tools/Plerotus/Armas/EXO-MORPH — Exportar FBX (Braços Estendidos)", false, 41)]
    public static void ExportNeutralRigPoseFbx()
    {
        ExportExoMorphFbx(neutralRigPose: true, defaultFileName: "ExoMorph_Prototype_RigPose.fbx");
    }

    private static void ExportExoMorphFbx(bool neutralRigPose, string defaultFileName)
    {
        string savePath = EditorUtility.SaveFilePanel(
            neutralRigPose ? "Exportar EXO-MORPH FBX (Pose Neutra / Rigging)" : "Exportar EXO-MORPH FBX (Pose Aranha)",
            DefaultOutputFolder,
            defaultFileName,
            "fbx");

        if (string.IsNullOrEmpty(savePath))
        {
            return;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultPrefabPath);
        if (prefab == null)
        {
            prefab = Resources.Load<GameObject>("ExoMorph");
        }

        if (prefab == null)
        {
            EditorUtility.DisplayDialog("EXO-MORPH FBX Exporter", $"Prefab do EXO-MORPH não encontrado em:\n{DefaultPrefabPath}", "OK");
            return;
        }

        GameObject tempRoot = null;
        try
        {
            tempRoot = Object.Instantiate(prefab);
            tempRoot.name = "EXO_MORPH_Prototype";
            tempRoot.transform.position = Vector3.zero;
            tempRoot.transform.rotation = Quaternion.identity;
            tempRoot.transform.localScale = Vector3.one;

            // Garante a construção da geometria articulada multi-eixo atualizada
            ExoMorphWeapon.BuildArticulatedPrototypeVisuals(tempRoot.transform, isDisplayReplica: false);

            if (neutralRigPose)
            {
                ExoMorphWeapon.ApplyNeutralRigPose(tempRoot.transform);
            }

            // Limpa blocos legados desativados, VFX de rastro, colisores e scripts para deixar o FBX 100% limpo no Blender
            StripLegacyAndRuntimeObjects(tempRoot);

            ExportModelOptions options = new ExportModelOptions
            {
                ExportFormat = ExportFormat.Binary, // Obrigatório para importação nativa no Blender
                ModelAnimIncludeOption = Include.Model,
                KeepInstances = false,
                ObjectPosition = ObjectPosition.LocalCentered,
                UseMayaCompatibleNames = false
            };

            string exportedPath = ModelExporter.ExportObject(savePath, tempRoot, options);

            if (!string.IsNullOrEmpty(exportedPath))
            {
                string projectAssets = Path.GetFullPath(Application.dataPath);
                string exportedFull = Path.GetFullPath(exportedPath);
                if (exportedFull.StartsWith(projectAssets, System.StringComparison.OrdinalIgnoreCase))
                {
                    AssetDatabase.Refresh();
                }

                Debug.Log($"[ExoMorphFbxExporter] FBX Binário exportado com sucesso para Blender: {exportedPath}");
                EditorUtility.RevealInFinder(exportedPath);
            }
            else
            {
                EditorUtility.DisplayDialog("EXO-MORPH FBX Exporter", "Falha ao exportar o arquivo FBX. Verifique o Console da Unity.", "OK");
            }
        }
        finally
        {
            if (tempRoot != null)
            {
                Object.DestroyImmediate(tempRoot);
            }
        }
    }

    private static void StripLegacyAndRuntimeObjects(GameObject root)
    {
        // Remove colisores e MonoBehaviours
        foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(col);
        }
        foreach (Rigidbody rb in root.GetComponentsInChildren<Rigidbody>(true))
        {
            Object.DestroyImmediate(rb);
        }
        foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            Object.DestroyImmediate(mb);
        }

        // Remove objetos legados ocultos e meshes de rastro de energia (desativados)
        Transform[] allChildren = root.GetComponentsInChildren<Transform>(true);
        for (int i = allChildren.Length - 1; i >= 0; i--)
        {
            Transform tr = allChildren[i];
            if (tr == null || tr == root.transform) continue;

            string n = tr.name;
            if (n == "BackpackCore" || n == "ShoulderJoint" || n == "HydraulicShaft" || n == "LegacyPierceTip" || n == "ThrustLanceFlash")
            {
                Object.DestroyImmediate(tr.gameObject);
            }
        }
    }
}
#endif
