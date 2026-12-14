using System.IO;
using UnityEditor;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements.EditorTools
{
    /// <summary>
    /// Ferramenta de Editor que gera, dentro da pasta do desafio, os assets configuráveis das conquistas:
    ///   - 5 AchievementDefinition + 1 AchievementDatabase (ScriptableObjects editáveis no Inspector);
    ///   - Prefab do card (AchievementToast);
    ///   - Prefab do sistema completo (TraineeAchievementSystem) já apontando para o banco gerado.
    /// Nunca sobrescreve assets existentes, então ajustes feitos à mão são preservados.
    /// Menu: Tools > Trainee Challenge > Generate Achievement Assets.
    /// </summary>
    public static class AchievementAssetGenerator
    {
        private const string OutputFolder = "Assets/_Project/Prefabs/UI/TraineeChallenge/Achievements";
        private const string DataFolder = OutputFolder + "/Data";

        // O banco fica em Resources para o jogo carregá-lo em qualquer cena (ver AchievementDatabase.LoadOrCreateDefault).
        private const string ResourcesFolder = OutputFolder + "/Resources";

        [MenuItem("Tools/Trainee Challenge/Generate Achievement Assets")]
        public static void Generate()
        {
            EnsureFolder(OutputFolder);
            EnsureFolder(DataFolder);
            EnsureFolder(ResourcesFolder);

            AchievementDatabase database = CreateOrLoadDatabase();
            AchievementToastView toastPrefab = CreateOrLoadToastPrefab();
            CreateSystemPrefabIfMissing(database, toastPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = database;
            Debug.Log($"[Achievements] Assets gerados/atualizados em '{OutputFolder}'.");
        }

        private static AchievementDatabase CreateOrLoadDatabase()
        {
            string databasePath = $"{ResourcesFolder}/{AchievementDatabase.ResourceName}.asset";
            AchievementDatabase database = AssetDatabase.LoadAssetAtPath<AchievementDatabase>(databasePath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<AchievementDatabase>();
                AssetDatabase.CreateAsset(database, databasePath);
            }

            // Usa o catálogo padrão em memória como modelo para cada conquista que ainda não tem asset.
            AchievementDatabase template = AchievementDatabase.CreateDefault();
            foreach (AchievementDefinition source in template.achievements)
            {
                string assetPath = $"{DataFolder}/{source.achievementId}.asset";
                AchievementDefinition definition = AssetDatabase.LoadAssetAtPath<AchievementDefinition>(assetPath);

                if (definition == null)
                {
                    definition = Object.Instantiate(source);
                    definition.hideFlags = HideFlags.None;
                    definition.name = source.achievementId;
                    AssetDatabase.CreateAsset(definition, assetPath);
                }

                if (!database.achievements.Contains(definition)) database.achievements.Add(definition);
            }

            foreach (AchievementDefinition source in template.achievements) Object.DestroyImmediate(source);
            Object.DestroyImmediate(template);

            EditorUtility.SetDirty(database);
            return database;
        }

        private static AchievementToastView CreateOrLoadToastPrefab()
        {
            string prefabPath = OutputFolder + "/AchievementToast.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null) return existing.GetComponent<AchievementToastView>();

            AchievementToastView temp = AchievementToastView.CreateDefault(null);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp.gameObject, prefabPath);
            Object.DestroyImmediate(temp.gameObject);
            return saved != null ? saved.GetComponent<AchievementToastView>() : null;
        }

        private static void CreateSystemPrefabIfMissing(AchievementDatabase database, AchievementToastView toastPrefab)
        {
            string prefabPath = OutputFolder + "/TraineeAchievementSystem.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null) return;

            GameObject temp = AchievementSystemBootstrap.CreateSystem(database);
            AchievementToastQueue queue = temp.GetComponent<AchievementToastQueue>();
            if (queue != null) queue.toastPrefab = toastPrefab;

            PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
            Object.DestroyImmediate(temp);
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;

            string parent = Path.GetDirectoryName(assetFolderPath)?.Replace('\\', '/');
            string folderName = Path.GetFileName(assetFolderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
