using System.IO;
using LeavingPlerotus.TraineeChallenge.OffScreenIndicator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Editor
{
    /// <summary>
    /// Utilitário de Editor para gerar o Sprite de seta, o Prefab do marcador e o Canvas completo
    /// do Indicador Vetorial de Ameaças Fora da Tela de forma isolada e não-invasiva.
    /// </summary>
    public static class OffScreenIndicatorSetupEditor
    {
        private const string PrefabFolder = "Assets/_Project/Prefabs/UI/TraineeChallenge";
        private const string ArrowTexturePath = PrefabFolder + "/OffScreenArrow.png";
        private const string MarkerPrefabPath = PrefabFolder + "/OffScreenThreatMarker.prefab";
        private const string CanvasPrefabPath = PrefabFolder + "/OffScreenIndicatorCanvas.prefab";

        [MenuItem("Tools/Trainee Challenge/Off-Screen Indicator/Criar Prefab e Canvas na Cena")]
        public static void CreatePrefabAndCanvasInScene()
        {
            EnsureFolder(PrefabFolder);

            Sprite arrowSprite = GetOrCreateArrowSprite();
            OffScreenIndicatorItem markerPrefab = CreateOrUpdateMarkerPrefab(arrowSprite);
            GameObject canvasPrefab = CreateOrUpdateCanvasPrefab(markerPrefab);

            PlaceCanvasInCurrentScene(canvasPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[OffScreenIndicatorSetupEditor] Prefabs criados e Canvas posicionado na cena aberta com sucesso!");
        }

        private static Sprite GetOrCreateArrowSprite()
        {
            if (!File.Exists(ArrowTexturePath))
            {
                const int size = 128;
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[size * size];

                for (int y = 0; y < size; y++)
                {
                    float ny = y / (float)(size - 1);
                    for (int x = 0; x < size; x++)
                    {
                        float nx = (x / (float)(size - 1)) * 2f - 1f; // [-1, 1]
                        Color pixel = Color.clear;

                        // Desenha uma seta/chevron pontiaguda apontando para cima (+Y)
                        if (ny >= 0.14f && ny <= 0.94f)
                        {
                            float t = Mathf.InverseLerp(0.94f, 0.14f, ny);
                            float outerHalfWidth = t * 0.72f;
                            float innerCutY = 0.34f;
                            float innerHalfWidth = Mathf.InverseLerp(0.55f, 0.14f, ny) * 0.38f;

                            bool insideOuter = Mathf.Abs(nx) <= outerHalfWidth;
                            bool insideInnerCut = ny < innerCutY && Mathf.Abs(nx) < innerHalfWidth;

                            if (insideOuter && !insideInnerCut)
                            {
                                // Suavização sutil nas bordas
                                float edgeDist = outerHalfWidth - Mathf.Abs(nx);
                                float alpha = Mathf.Clamp01(edgeDist * 18f);
                                pixel = new Color(1f, 1f, 1f, alpha);
                            }
                        }

                        pixels[y * size + x] = pixel;
                    }
                }

                tex.SetPixels(pixels);
                tex.Apply();
                File.WriteAllBytes(ArrowTexturePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(ArrowTexturePath, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer = AssetImporter.GetAtPath(ArrowTexturePath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(ArrowTexturePath);
        }

        private static OffScreenIndicatorItem CreateOrUpdateMarkerPrefab(Sprite arrowSprite)
        {
            GameObject root = new GameObject("OffScreenThreatMarker");
            RectTransform rootRect = root.AddComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(56f, 56f);

            root.AddComponent<CanvasGroup>();
            OffScreenIndicatorItem item = root.AddComponent<OffScreenIndicatorItem>();

            // Pivô que rotaciona na direção do perigo
            GameObject pivotObj = new GameObject("ArrowPivot");
            pivotObj.transform.SetParent(root.transform, false);
            RectTransform pivotRect = pivotObj.AddComponent<RectTransform>();
            pivotRect.anchorMin = Vector2.zero;
            pivotRect.anchorMax = Vector2.one;
            pivotRect.offsetMin = Vector2.zero;
            pivotRect.offsetMax = Vector2.zero;

            // Imagem da seta dentro do pivô
            GameObject arrowObj = new GameObject("ArrowImage");
            arrowObj.transform.SetParent(pivotObj.transform, false);
            RectTransform arrowRect = arrowObj.AddComponent<RectTransform>();
            arrowRect.anchorMin = Vector2.zero;
            arrowRect.anchorMax = Vector2.one;
            arrowRect.offsetMin = Vector2.zero;
            arrowRect.offsetMax = Vector2.zero;

            Image arrowImg = arrowObj.AddComponent<Image>();
            arrowImg.sprite = arrowSprite;
            arrowImg.raycastTarget = false;
            arrowImg.preserveAspect = true;

            // Distintivo opcional central (não rotacionado)
            GameObject badgeObj = new GameObject("CategoryBadge");
            badgeObj.transform.SetParent(root.transform, false);
            RectTransform badgeRect = badgeObj.AddComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0.5f, 0.5f);
            badgeRect.anchorMax = new Vector2(0.5f, 0.5f);
            badgeRect.sizeDelta = new Vector2(20f, 20f);

            Image badgeImg = badgeObj.AddComponent<Image>();
            badgeImg.raycastTarget = false;
            badgeImg.enabled = false;

            item.arrowPivot = pivotRect;
            item.arrowImage = arrowImg;
            item.categoryBadgeImage = badgeImg;

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, MarkerPrefabPath);
            Object.DestroyImmediate(root);

            return savedPrefab.GetComponent<OffScreenIndicatorItem>();
        }

        private static GameObject CreateOrUpdateCanvasPrefab(OffScreenIndicatorItem markerPrefab)
        {
            GameObject canvasRoot = new GameObject("OffScreenIndicatorCanvas");
            Canvas canvas = canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            CanvasScaler scaler = canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            OffScreenThreatTracker tracker = canvasRoot.AddComponent<OffScreenThreatTracker>();
            OffScreenIndicatorController controller = canvasRoot.AddComponent<OffScreenIndicatorController>();
            controller.threatTracker = tracker;
            controller.canvasRectTransform = canvasRoot.GetComponent<RectTransform>();
            controller.markerPrefab = markerPrefab;
            controller.EnsureDefaultProfiles();

            GameObject savedCanvas = PrefabUtility.SaveAsPrefabAsset(canvasRoot, CanvasPrefabPath);
            Object.DestroyImmediate(canvasRoot);

            return savedCanvas;
        }

        private static void PlaceCanvasInCurrentScene(GameObject canvasPrefab)
        {
            if (canvasPrefab == null) return;

            OffScreenIndicatorController existing = Object.FindFirstObjectByType<OffScreenIndicatorController>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                return;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(canvasPrefab);
            Undo.RegisterCreatedObjectUndo(instance, "Place OffScreenIndicatorCanvas");
            EditorSceneManager.MarkSceneDirty(instance.scene);
            Selection.activeGameObject = instance;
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
}
