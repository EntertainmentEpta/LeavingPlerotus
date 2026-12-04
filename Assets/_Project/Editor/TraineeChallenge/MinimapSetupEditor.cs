using System.IO;
using LeavingPlerotus.TraineeChallenge.Minimap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Editor
{
    /// <summary>
    /// Utilitário de Editor para gerar os sprites de ícones e o Prefab completo do Minimapa
    /// posicionado no canto superior esquerdo da cena Sandbox aberta.
    /// </summary>
    public static class MinimapSetupEditor
    {
        private const string PrefabFolder = "Assets/_Project/Prefabs/UI/TraineeChallenge/Minimap";
        private const string PlayerSpritePath = PrefabFolder + "/Minimap_PlayerArrow.png";
        private const string MerchantSpritePath = PrefabFolder + "/Minimap_MerchantIcon.png";
        private const string LoreSpritePath = PrefabFolder + "/Minimap_LoreBookIcon.png";
        private const string ClampArrowSpritePath = PrefabFolder + "/Minimap_ClampArrow.png";
        private const string CanvasPrefabPath = PrefabFolder + "/MinimapCanvas.prefab";
        private const string TerminalPrefabPath = PrefabFolder + "/MinimapTerminal_Eptinho.prefab";

        [MenuItem("Tools/Trainee Challenge/Minimap/Criar Prefab e Canvas na Cena")]
        public static void CreatePrefabAndCanvasInScene()
        {
            EnsureFolder(PrefabFolder);

            Sprite playerSprite = CreateOrLoadSprite(PlayerSpritePath, GeneratePlayerArrowTexture);
            Sprite merchantSprite = CreateOrLoadSprite(MerchantSpritePath, GenerateMerchantIconTexture);
            Sprite loreSprite = CreateOrLoadSprite(LoreSpritePath, GenerateLoreBookTexture);
            Sprite clampArrowSprite = CreateOrLoadSprite(ClampArrowSpritePath, GenerateClampArrowTexture);

            GameObject canvasPrefab = CreateOrUpdateMinimapCanvasPrefab(playerSprite, merchantSprite, loreSprite, clampArrowSprite);
            PlaceCanvasInCurrentScene(canvasPrefab);

            GameObject terminalPrefab = CreateOrUpdateTerminalPrefab();
            PlaceTerminalInCurrentScene(terminalPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[MinimapSetupEditor] Prefabs do Minimapa e Terminal criados e posicionados na cena!");
        }

        [MenuItem("Tools/Trainee Challenge/Minimap/Criar Terminal na Cena")]
        public static void CreateTerminalOnlyInScene()
        {
            EnsureFolder(PrefabFolder);
            GameObject terminalPrefab = CreateOrUpdateTerminalPrefab();
            PlaceTerminalInCurrentScene(terminalPrefab);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static GameObject CreateOrUpdateMinimapCanvasPrefab(
            Sprite playerSprite,
            Sprite merchantSprite,
            Sprite loreSprite,
            Sprite clampArrowSprite)
        {
            GameObject canvasRoot = new GameObject("MinimapCanvas");
            Canvas canvas = canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 45;

            CanvasScaler scaler = canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            MinimapUpgradeModule upgradeMod = canvasRoot.AddComponent<MinimapUpgradeModule>();
            MinimapTopologyScanner scanner = canvasRoot.AddComponent<MinimapTopologyScanner>();
            MinimapController controller = canvasRoot.AddComponent<MinimapController>();

            // Painel principal ancorado obrigatoriamente no CANTO SUPERIOR ESQUERDO
            GameObject panelObj = new GameObject("MinimapPanel");
            panelObj.transform.SetParent(canvasRoot.transform, false);
            RectTransform panelRect = panelObj.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(24f, -24f);
            panelRect.sizeDelta = new Vector2(240f, 240f);

            Image panelBg = panelObj.AddComponent<Image>();
            panelBg.color = new Color(0.04f, 0.05f, 0.08f, 0.90f);
            panelBg.raycastTarget = false;

            Outline panelBorder = panelObj.AddComponent<Outline>();
            panelBorder.effectColor = new Color(0.25f, 0.85f, 0.95f, 0.65f);
            panelBorder.effectDistance = new Vector2(2f, -2f);

            // Visor interno com RectMask2D
            GameObject viewportObj = new GameObject("Viewport");
            viewportObj.transform.SetParent(panelObj.transform, false);
            RectTransform viewportRect = viewportObj.AddComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = new Vector2(6f, 6f);
            viewportRect.offsetMax = new Vector2(-6f, -6f);
            viewportObj.AddComponent<RectMask2D>();

            // Container do mapa que se move inversamente ao jogador
            GameObject mapContainerObj = new GameObject("MapContentContainer");
            mapContainerObj.transform.SetParent(viewportObj.transform, false);
            RectTransform mapContainerRect = mapContainerObj.AddComponent<RectTransform>();
            mapContainerRect.anchorMin = new Vector2(0.5f, 0.5f);
            mapContainerRect.anchorMax = new Vector2(0.5f, 0.5f);
            mapContainerRect.pivot = new Vector2(0.5f, 0.5f);
            mapContainerRect.sizeDelta = Vector2.zero;

            GameObject corridorsLayer = new GameObject("CorridorsLayer");
            corridorsLayer.transform.SetParent(mapContainerObj.transform, false);
            RectTransform corrRect = corridorsLayer.AddComponent<RectTransform>();
            corrRect.anchorMin = new Vector2(0.5f, 0.5f);
            corrRect.anchorMax = new Vector2(0.5f, 0.5f);

            GameObject roomsLayer = new GameObject("RoomsLayer");
            roomsLayer.transform.SetParent(mapContainerObj.transform, false);
            RectTransform roomsRect = roomsLayer.AddComponent<RectTransform>();
            roomsRect.anchorMin = new Vector2(0.5f, 0.5f);
            roomsRect.anchorMax = new Vector2(0.5f, 0.5f);

            // Ícone fixo do astronauta no centro do visor
            GameObject playerIconObj = new GameObject("PlayerCenterIcon");
            playerIconObj.transform.SetParent(viewportObj.transform, false);
            RectTransform playerIconRect = playerIconObj.AddComponent<RectTransform>();
            playerIconRect.anchorMin = new Vector2(0.5f, 0.5f);
            playerIconRect.anchorMax = new Vector2(0.5f, 0.5f);
            playerIconRect.pivot = new Vector2(0.5f, 0.5f);
            playerIconRect.sizeDelta = new Vector2(20f, 20f);
            Image playerImg = playerIconObj.AddComponent<Image>();
            playerImg.sprite = playerSprite;
            playerImg.color = new Color(0.25f, 0.95f, 1.0f, 1.0f);
            playerImg.raycastTarget = false;
            playerImg.preserveAspect = true;

            // Camada de ícones presos na borda (Radar Clamping)
            GameObject clampedLayer = new GameObject("ClampedBorderIconsLayer");
            clampedLayer.transform.SetParent(viewportObj.transform, false);
            RectTransform clampedRect = clampedLayer.AddComponent<RectTransform>();
            clampedRect.anchorMin = new Vector2(0.5f, 0.5f);
            clampedRect.anchorMax = new Vector2(0.5f, 0.5f);
            clampedRect.sizeDelta = Vector2.zero;

            controller.upgradeModule = upgradeMod;
            controller.topologyScanner = scanner;
            controller.minimapPanelRoot = panelObj;
            controller.viewportRect = viewportRect;
            controller.mapContentContainer = mapContainerRect;
            controller.corridorsLayer = corridorsLayer.transform;
            controller.roomsLayer = roomsLayer.transform;
            controller.playerCenterIcon = playerIconRect;
            controller.clampedBorderIconsLayer = clampedLayer.transform;
            controller.merchantIconSprite = merchantSprite;
            controller.loreIconSprite = loreSprite;
            controller.clampArrowSprite = clampArrowSprite;

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(canvasRoot, CanvasPrefabPath);
            Object.DestroyImmediate(canvasRoot);
            return savedPrefab;
        }

        private static void PlaceCanvasInCurrentScene(GameObject canvasPrefab)
        {
            if (canvasPrefab == null) return;

            MinimapController existing = Object.FindFirstObjectByType<MinimapController>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                return;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(canvasPrefab);
            Undo.RegisterCreatedObjectUndo(instance, "Place MinimapCanvas");
            EditorSceneManager.MarkSceneDirty(instance.scene);
            Selection.activeGameObject = instance;
        }

        private static GameObject CreateOrUpdateTerminalPrefab()
        {
            GameObject root = new GameObject("MinimapTerminal_Eptinho");
            root.AddComponent<MinimapTerminalInteract>();
            root.AddComponent<MinimapTerminalUI>();

            // Base do console
            GameObject basePedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            basePedestal.name = "ConsoleBase";
            basePedestal.transform.SetParent(root.transform, false);
            basePedestal.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            basePedestal.transform.localScale = new Vector3(0.75f, 1.1f, 0.55f);

            // Tela holográfica ciano
            GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            screen.name = "HoloScreen";
            screen.transform.SetParent(root.transform, false);
            screen.transform.localPosition = new Vector3(0f, 1.25f, 0f);
            screen.transform.localRotation = Quaternion.Euler(-20f, 0f, 0f);
            screen.transform.localScale = new Vector3(0.68f, 0.42f, 0.06f);
            Object.DestroyImmediate(screen.GetComponent<Collider>());

            Material screenMat = AssetDatabase.LoadAssetAtPath<Material>(PrefabFolder + "/TerminalScreenMat.mat");
            if (screenMat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                screenMat = new Material(s);
                Color cyan = new Color(0.18f, 0.85f, 1.0f, 1.0f);
                screenMat.SetColor("_BaseColor", cyan);
                screenMat.color = cyan;
                AssetDatabase.CreateAsset(screenMat, PrefabFolder + "/TerminalScreenMat.mat");
            }
            screen.GetComponent<Renderer>().sharedMaterial = screenMat;

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, TerminalPrefabPath);
            Object.DestroyImmediate(root);
            return savedPrefab;
        }

        private static void PlaceTerminalInCurrentScene(GameObject terminalPrefab)
        {
            if (terminalPrefab == null) return;

            MinimapTerminalInteract existing = Object.FindFirstObjectByType<MinimapTerminalInteract>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                return;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(terminalPrefab);
            PlayerM player = Object.FindFirstObjectByType<PlayerM>();
            if (player != null)
            {
                instance.transform.position = player.transform.position + player.transform.forward * 2.5f;
            }
            else
            {
                instance.transform.position = new Vector3(2f, 0f, 2f);
            }

            Undo.RegisterCreatedObjectUndo(instance, "Place MinimapTerminal_Eptinho");
            EditorSceneManager.MarkSceneDirty(instance.scene);
        }

        private static Sprite CreateOrLoadSprite(string assetPath, System.Func<Texture2D> generator)
        {
            if (!File.Exists(assetPath))
            {
                Texture2D tex = generator();
                File.WriteAllBytes(assetPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static Texture2D GeneratePlayerArrowTexture()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    Color c = Color.clear;
                    if (ny >= 0.12f && ny <= 0.92f)
                    {
                        float halfW = Mathf.InverseLerp(0.92f, 0.12f, ny) * 0.72f;
                        if (Mathf.Abs(nx) <= halfW && !(ny < 0.30f && Mathf.Abs(nx) < halfW * 0.45f))
                        {
                            c = Color.white;
                        }
                    }
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D GenerateMerchantIconTexture()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    // Losango / gema de comércio com centro recortado
                    float manhattan = Mathf.Abs(nx) + Mathf.Abs(ny);
                    bool inside = manhattan <= 0.85f && manhattan >= 0.30f;
                    bool centerDot = manhattan <= 0.18f;
                    tex.SetPixel(x, y, (inside || centerDot) ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D GenerateLoreBookTexture()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)(size - 1);
                    // Silhueta simples de livro/caderno aberto
                    bool outer = nx >= 0.12f && nx <= 0.88f && ny >= 0.18f && ny <= 0.82f;
                    bool spineCut = Mathf.Abs(nx - 0.5f) <= 0.04f;
                    bool pageCut = (ny >= 0.28f && ny <= 0.72f) && (Mathf.Abs(nx - 0.31f) <= 0.11f || Mathf.Abs(nx - 0.69f) <= 0.11f);
                    Color c = (outer && !spineCut && !pageCut) ? Color.white : Color.clear;
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D GenerateClampArrowTexture()
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    float halfW = Mathf.InverseLerp(0.9f, 0.15f, ny) * 0.8f;
                    bool inside = ny >= 0.15f && ny <= 0.9f && Mathf.Abs(nx) <= halfW;
                    tex.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return tex;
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
