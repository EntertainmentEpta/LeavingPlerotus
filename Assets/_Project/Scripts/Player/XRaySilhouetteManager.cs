using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Sistema de Silhueta X-Ray (estilo Hades / Diablo) para paredes altas na Dungeon:
/// • Mantém a câmera 100% estável (zero tontura / zero mudança de ângulo).
/// • Quando uma parede sólida bloqueia a linha de visão da câmera até o Player ou Inimigos,
///   exibe uma silhueta holográfica limpa apenas nos pixels ocultos atrás da parede (ZTest Greater + Stencil).
/// • Paredes continuam 100% sólidas (nunca expõe o interior oco de malhas orgânicas).
/// </summary>
public class XRaySilhouetteManager : MonoBehaviour
{
    [Header("Configurações Gerais")]
    public bool enablePlayerXRay = true;
    public bool enableEnemyXRay = true;
    [Tooltip("Desativa na Base (onde as paredes da nave já usam o shader DitherWall_URP).")]
    public bool disableInBase = true;
    [Tooltip("Referência direta ao shader Custom/XRaySilhouette_URP (fallback automático via Shader.Find).")]
    public Shader silhouetteShader;

    [Header("Visual da Silhueta do Player")]
    public Color playerCoreColor = new Color(0.12f, 0.85f, 1.0f, 0.28f);
    public Color playerRimColor = new Color(0.55f, 0.98f, 1.0f, 0.95f);
    [Range(0.5f, 6f)] public float playerRimPower = 2.0f;

    [Header("Visual da Silhueta de Inimigos")]
    public Color enemyCoreColor = new Color(1.0f, 0.22f, 0.16f, 0.24f);
    public Color enemyRimColor = new Color(1.0f, 0.55f, 0.25f, 0.90f);
    [Range(0.5f, 6f)] public float enemyRimPower = 2.2f;
    [Tooltip("Distância máxima da câmera para verificar silhueta em inimigos.")]
    public float enemyCheckMaxDistance = 28f;

    [Header("Suavização")]
    public float fadeInSpeed = 14f;
    public float fadeOutSpeed = 10f;

    private sealed class TrackedTarget
    {
        public Transform root;
        public DummyHealth dummyHealth;
        public ShardSwarmHealth swarmHealth;
        public BossController bossController;
        public bool isPlayer;
        public float currentAlpha;
        public bool isOccluded;
        public Material runtimeMat;
        public Material maskOnlyMat;
        public readonly List<Renderer> sourceRenderers = new List<Renderer>();
        public readonly List<Renderer> overlayRenderers = new List<Renderer>();
        public readonly List<Renderer> maskSourceRenderers = new List<Renderer>();
        public readonly List<Renderer> maskOverlayRenderers = new List<Renderer>();
        public int lastKnownActiveRendererCount = -1;
        public int lastKnownMaskRendererCount = -1;
    }

    private static readonly int PropCoreColor = Shader.PropertyToID("_CoreColor");
    private static readonly int PropRimColor = Shader.PropertyToID("_RimColor");
    private static readonly int PropRimPower = Shader.PropertyToID("_RimPower");
    private static readonly int PropOpacity = Shader.PropertyToID("_Opacity");
    private static readonly int PropStencilRef = Shader.PropertyToID("_StencilRef");

    private Camera cachedCamera;
    private TrackedTarget playerTarget;
    private readonly Dictionary<int, TrackedTarget> enemyTargets = new Dictionary<int, TrackedTarget>();
    private readonly List<int> staleEnemyIds = new List<int>();
    private float nextEnemyScanTime;
    private float nextPlayerRefreshTime;

    private void Awake()
    {
        cachedCamera = GetComponent<Camera>() ?? Camera.main;
        EnsureShader();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        ClearAllTargets();
    }

    private void OnDestroy()
    {
        ClearAllTargets();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ClearEnemyTargets();
        nextEnemyScanTime = Time.time + 0.35f;
        nextPlayerRefreshTime = Time.time + 0.1f;
    }

    private void EnsureShader()
    {
        if (silhouetteShader == null)
        {
            silhouetteShader = Shader.Find("Custom/XRaySilhouette_URP");
        }
    }

    private bool IsDisabledInCurrentScene()
    {
        if (!disableInBase) return false;
        string sceneName = SceneManager.GetActiveScene().name;
        return sceneName == "Base" || sceneName == "BaseLab";
    }

    private void LateUpdate()
    {
        if (cachedCamera == null) cachedCamera = GetComponent<Camera>() ?? Camera.main;
        if (cachedCamera == null) return;

        EnsureShader();
        if (silhouetteShader == null) return;

        bool activeInScene = !IsDisabledInCurrentScene();
        float dt = Time.deltaTime;

        // 1. Player X-Ray
        if (enablePlayerXRay && activeInScene)
        {
            UpdatePlayerTarget(dt);
        }
        else if (playerTarget != null)
        {
            FadeAndSetOverlay(playerTarget, false, dt);
        }

        // 2. Enemy X-Ray
        if (enableEnemyXRay && activeInScene)
        {
            if (Time.time >= nextEnemyScanTime)
            {
                nextEnemyScanTime = Time.time + 0.40f;
                ScanNearbyEnemies();
            }
            UpdateEnemyTargets(dt);
        }
        else if (enemyTargets.Count > 0)
        {
            ClearEnemyTargets();
        }
    }

    private void UpdatePlayerTarget(float dt)
    {
        if (playerTarget == null || playerTarget.root == null)
        {
            Transform playerTr = FindPlayerTransform();
            if (playerTr == null) return;
            playerTarget = CreateTrackedTarget(playerTr, isPlayer: true, dummy: null, swarm: null);
        }

        // Se o jogador trocou de skin, equipamento (ex: EXO-MORPH) ou modelo ativo, reconstrói os overlays automaticamente
        if (Time.time >= nextPlayerRefreshTime)
        {
            nextPlayerRefreshTime = Time.time + 0.5f;
            int activeCount = CountEligibleBodyRenderers(playerTarget.root, isPlayer: true);
            int maskCount = CountEligibleEquipmentMaskRenderers(playerTarget.root);
            if (activeCount != playerTarget.lastKnownActiveRendererCount ||
                maskCount != playerTarget.lastKnownMaskRendererCount)
            {
                RebuildOverlaysForTarget(playerTarget);
            }
        }

        // O shader 2-pass (StencilMask LEqual + Silhouette Greater) resolve a oclusão 100% na GPU,
        // funcionando mesmo em paredes altas cuja malha visual não tenha MeshCollider!
        FadeAndSetOverlay(playerTarget, shouldShow: true, dt);
    }

    private void ScanNearbyEnemies()
    {
        Vector3 camPos = cachedCamera.transform.position;
        float maxDistSqr = enemyCheckMaxDistance * enemyCheckMaxDistance;

        DummyHealth[] dummies = Object.FindObjectsByType<DummyHealth>(FindObjectsSortMode.None);
        for (int i = 0; i < dummies.Length; i++)
        {
            DummyHealth d = dummies[i];
            if (d == null || !d.gameObject.activeInHierarchy || d.CurrentHealth <= 0) continue;
            // Ignora inimigos com mecânica própria de stealth/invisibilidade ou objetos/props destrutíveis do Boss
            // (Casulo, Orbes com malhas duplas sobrepostas, Pilares e Espinhos não devem exibir X-Ray)
            if (IsExcludedFromXRay(d.gameObject)) continue;
            if ((d.transform.position - camPos).sqrMagnitude > maxDistSqr) continue;

            int id = d.gameObject.GetInstanceID();
            if (!enemyTargets.ContainsKey(id))
            {
                enemyTargets[id] = CreateTrackedTarget(d.transform, isPlayer: false, dummy: d, swarm: null);
            }
        }

        ShardSwarmHealth[] swarms = Object.FindObjectsByType<ShardSwarmHealth>(FindObjectsSortMode.None);
        for (int i = 0; i < swarms.Length; i++)
        {
            ShardSwarmHealth s = swarms[i];
            if (s == null || !s.gameObject.activeInHierarchy || s.CurrentHealth <= 0) continue;
            if ((s.transform.position - camPos).sqrMagnitude > maxDistSqr) continue;

            int id = s.gameObject.GetInstanceID();
            if (!enemyTargets.ContainsKey(id))
            {
                enemyTargets[id] = CreateTrackedTarget(s.transform, isPlayer: false, dummy: null, swarm: s);
            }
        }
    }

    private void UpdateEnemyTargets(float dt)
    {
        staleEnemyIds.Clear();
        Vector3 camPos = cachedCamera.transform.position;
        float maxDistSqr = (enemyCheckMaxDistance + 4f) * (enemyCheckMaxDistance + 4f);

        foreach (var kvp in enemyTargets)
        {
            TrackedTarget target = kvp.Value;
            bool dead = target.root == null ||
                        !target.root.gameObject.activeInHierarchy ||
                        (target.dummyHealth != null && target.dummyHealth.CurrentHealth <= 0) ||
                        (target.swarmHealth != null && target.swarmHealth.CurrentHealth <= 0) ||
                        (target.root.position - camPos).sqrMagnitude > maxDistSqr;

            if (dead)
            {
                staleEnemyIds.Add(kvp.Key);
                continue;
            }

            // Só ativa a silhueta GPU se pelo menos um renderer real do inimigo estiver visível/ativo
            // e se o alvo não estiver escondido dentro do Casulo (Fase 1), em Refração (Fase 2) ou enterrado no Burrow (Fase 3)
            bool hasVisibleBody = HasAnyActiveSourceRenderer(target);
            bool hideImmediately = false;
            BossController bossCtrl = target.bossController;
            if (bossCtrl != null)
            {
                if (bossCtrl.CurrentPhase <= 1 || bossCtrl.IsDead || bossCtrl.ShouldSuppressXRay)
                {
                    hasVisibleBody = false;
                    hideImmediately = bossCtrl.ShouldSuppressXRay;
                }
                else
                {
                    int activeCount = CountEligibleBodyRenderers(target.root, isPlayer: false);
                    if (activeCount != target.lastKnownActiveRendererCount)
                    {
                        RebuildOverlaysForTarget(target);
                    }
                }
            }

            if (hideImmediately)
            {
                HideOverlayImmediately(target);
            }
            else
            {
                FadeAndSetOverlay(target, hasVisibleBody, dt);
            }
        }

        for (int i = 0; i < staleEnemyIds.Count; i++)
        {
            int id = staleEnemyIds[i];
            if (enemyTargets.TryGetValue(id, out TrackedTarget target))
            {
                DestroyTargetOverlays(target);
                enemyTargets.Remove(id);
            }
        }
    }

    private static bool IsExcludedFromXRay(GameObject go)
    {
        if (go == null) return true;
        if (go.GetComponent<SharpBlur>() != null || go.GetComponentInChildren<SharpBlur>() != null) return true;
        if (go.GetComponent<CristalCasulo>() != null || go.GetComponentInParent<CristalCasulo>() != null) return true;
        if (go.GetComponent<RochaGeocinese>() != null || go.GetComponentInParent<RochaGeocinese>() != null) return true;
        if (go.GetComponent<CrystalPillar>() != null || go.GetComponentInParent<CrystalPillar>() != null) return true;
        if (go.GetComponent<SpikeDamageDealer>() != null || go.GetComponentInParent<SpikeDamageDealer>() != null) return true;
        return false;
    }

    private TrackedTarget CreateTrackedTarget(Transform root, bool isPlayer, DummyHealth dummy, ShardSwarmHealth swarm)
    {
        Material mat = new Material(silhouetteShader);
        mat.name = isPlayer ? "Player_XRaySilhouette_Mat" : "Enemy_XRaySilhouette_Mat";
        mat.SetColor(PropCoreColor, isPlayer ? playerCoreColor : enemyCoreColor);
        mat.SetColor(PropRimColor, isPlayer ? playerRimColor : enemyRimColor);
        mat.SetFloat(PropRimPower, isPlayer ? playerRimPower : enemyRimPower);
        mat.SetFloat(PropOpacity, 0f);
        mat.SetFloat(PropStencilRef, isPlayer ? 77f : 78f);

        Material maskOnlyMat = null;
        if (isPlayer)
        {
            // Material exclusivo de Stencil Mask (_Opacity = 0 -> Pass 2 faz discard, só executa Pass 1 em Transparent+40)
            // Marca o Stencil=77 em qualquer malha de equipamento (ex: EXO-MORPH) na frente do Player para que
            // a própria arma/mochila NUNCA dispare o X-Ray azul no corpo do astronauta!
            maskOnlyMat = new Material(silhouetteShader);
            maskOnlyMat.name = "Player_EquipmentXRayMask_Mat";
            maskOnlyMat.SetFloat(PropOpacity, 0f);
            maskOnlyMat.SetFloat(PropStencilRef, 77f);
            maskOnlyMat.renderQueue = (int)RenderQueue.Transparent + 40;
        }

        TrackedTarget target = new TrackedTarget
        {
            root = root,
            dummyHealth = dummy,
            swarmHealth = swarm,
            bossController = isPlayer ? null : root.GetComponent<BossController>(),
            isPlayer = isPlayer,
            runtimeMat = mat,
            maskOnlyMat = maskOnlyMat,
            currentAlpha = 0f,
            isOccluded = false
        };

        RebuildOverlaysForTarget(target);
        return target;
    }

    private void RebuildOverlaysForTarget(TrackedTarget target)
    {
        if (target == null || target.root == null) return;

        for (int i = 0; i < target.overlayRenderers.Count; i++)
        {
            if (target.overlayRenderers[i] != null)
                Destroy(target.overlayRenderers[i].gameObject);
        }
        target.overlayRenderers.Clear();
        target.sourceRenderers.Clear();

        for (int i = 0; i < target.maskOverlayRenderers.Count; i++)
        {
            if (target.maskOverlayRenderers[i] != null)
                Destroy(target.maskOverlayRenderers[i].gameObject);
        }
        target.maskOverlayRenderers.Clear();
        target.maskSourceRenderers.Clear();

        Renderer[] allRenderers = target.root.GetComponentsInChildren<Renderer>(false);
        int eligibleCount = 0;
        int maskCount = 0;

        for (int i = 0; i < allRenderers.Length; i++)
        {
            Renderer src = allRenderers[i];
            bool isBody = IsEligibleBodyRenderer(src, target.isPlayer);
            bool isEquipMask = !isBody && target.isPlayer && target.maskOnlyMat != null && IsEligibleEquipmentMaskRenderer(src);
            if (!isBody && !isEquipMask) continue;

            Material chosenMat = isBody ? target.runtimeMat : target.maskOnlyMat;
            string suffix = isBody ? "_XRaySilhouette" : "_XRayMaskOnly";

            if (isBody) eligibleCount++;
            else maskCount++;

            if (src is SkinnedMeshRenderer smr && smr.sharedMesh != null)
            {
                GameObject cloneGo = new GameObject(src.name + suffix);
                cloneGo.transform.SetParent(src.transform, false);
                cloneGo.transform.localPosition = Vector3.zero;
                cloneGo.transform.localRotation = Quaternion.identity;
                cloneGo.transform.localScale = Vector3.one;

                SkinnedMeshRenderer overlaySmr = cloneGo.AddComponent<SkinnedMeshRenderer>();
                overlaySmr.sharedMesh = smr.sharedMesh;
                overlaySmr.bones = smr.bones;
                overlaySmr.rootBone = smr.rootBone;
                overlaySmr.localBounds = smr.localBounds;
                overlaySmr.updateWhenOffscreen = true;
                ConfigureOverlayRenderer(overlaySmr, chosenMat, smr.sharedMesh.subMeshCount);

                if (isBody)
                {
                    target.sourceRenderers.Add(smr);
                    target.overlayRenderers.Add(overlaySmr);
                }
                else
                {
                    target.maskSourceRenderers.Add(smr);
                    target.maskOverlayRenderers.Add(overlaySmr);
                }
            }
            else if (src is MeshRenderer mr)
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                GameObject cloneGo = new GameObject(src.name + suffix);
                cloneGo.transform.SetParent(src.transform, false);
                cloneGo.transform.localPosition = Vector3.zero;
                cloneGo.transform.localRotation = Quaternion.identity;
                cloneGo.transform.localScale = Vector3.one;

                MeshFilter overlayMf = cloneGo.AddComponent<MeshFilter>();
                overlayMf.sharedMesh = mf.sharedMesh;

                MeshRenderer overlayMr = cloneGo.AddComponent<MeshRenderer>();
                ConfigureOverlayRenderer(overlayMr, chosenMat, mf.sharedMesh.subMeshCount);

                if (isBody)
                {
                    target.sourceRenderers.Add(mr);
                    target.overlayRenderers.Add(overlayMr);
                }
                else
                {
                    target.maskSourceRenderers.Add(mr);
                    target.maskOverlayRenderers.Add(overlayMr);
                }
            }
        }

        target.lastKnownActiveRendererCount = eligibleCount;
        target.lastKnownMaskRendererCount = maskCount;
    }

    private void ConfigureOverlayRenderer(Renderer r, Material mat, int subMeshCount)
    {
        int count = Mathf.Max(1, subMeshCount);
        Material[] mats = new Material[count];
        for (int i = 0; i < count; i++) mats[i] = mat;

        r.sharedMaterials = mats;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        r.enabled = false;
    }

    private int CountEligibleBodyRenderers(Transform root, bool isPlayer)
    {
        if (root == null) return 0;
        Renderer[] all = root.GetComponentsInChildren<Renderer>(false);
        int count = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (IsEligibleBodyRenderer(all[i], isPlayer))
                count++;
        }
        return count;
    }

    private int CountEligibleEquipmentMaskRenderers(Transform root)
    {
        if (root == null) return 0;
        Renderer[] all = root.GetComponentsInChildren<Renderer>(false);
        int count = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (IsEligibleEquipmentMaskRenderer(all[i]))
                count++;
        }
        return count;
    }

    private bool IsEligibleEquipmentMaskRenderer(Renderer r)
    {
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
        if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) return false;

        string name = r.gameObject.name;
        if (name.EndsWith("_XRaySilhouette") || name.EndsWith("_XRayMaskOnly")) return false;

        string lower = name.ToLowerInvariant();
        if (lower.Contains("shadow") || lower.Contains("vfx") || lower.Contains("trail") ||
            lower.Contains("flash") || lower.Contains("steam") || lower.Contains("beam") ||
            lower.Contains("aim") || lower.Contains("indicator") || lower.Contains("decal") ||
            lower.Contains("ring") || lower.Contains("shield") || lower.Contains("aura") ||
            lower.Contains("canvas") || lower.Contains("healthbar") || lower.Contains("marker"))
        {
            return false;
        }

        if (r.GetComponentInParent<Canvas>() != null) return false;

        return r.GetComponentInParent<ExoMorphWeapon>() != null ||
               r.GetComponentInParent<WeaponOffset>() != null ||
               r.GetComponentInParent<BoomerangWeapon>() != null ||
               r.GetComponentInParent<GunAttack>() != null;
    }

    private bool IsEligibleBodyRenderer(Renderer r, bool isPlayer)
    {
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
        if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) return false;

        string name = r.gameObject.name;
        if (name.EndsWith("_XRaySilhouette") || name.EndsWith("_XRayMaskOnly")) return false;

        string lower = name.ToLowerInvariant();
        if (lower.Contains("shadow") || lower.Contains("vfx") || lower.Contains("trail") ||
            lower.Contains("aim") || lower.Contains("indicator") || lower.Contains("decal") ||
            lower.Contains("ring") || lower.Contains("shield") || lower.Contains("aura") ||
            lower.Contains("canvas") || lower.Contains("healthbar") || lower.Contains("marker"))
        {
            return false;
        }

        if (r.GetComponentInParent<Canvas>() != null) return false;

        // No Player, foca no corpo do astronauta (ignora armas/projéteis soltos para uma silhueta mais limpa)
        if (isPlayer)
        {
            if (r.GetComponentInParent<WeaponOffset>() != null) return false;
            if (r.GetComponentInParent<BoomerangWeapon>() != null) return false;
            if (r.GetComponentInParent<GunAttack>() != null) return false;
        }

        return true;
    }

    private bool HasAnyActiveSourceRenderer(TrackedTarget target)
    {
        if (target == null) return false;
        for (int i = 0; i < target.sourceRenderers.Count; i++)
        {
            Renderer r = target.sourceRenderers[i];
            if (r != null && r.enabled && r.gameObject.activeInHierarchy)
                return true;
        }
        return false;
    }

    private void HideOverlayImmediately(TrackedTarget target)
    {
        if (target == null) return;
        target.isOccluded = false;
        target.currentAlpha = 0f;

        if (target.runtimeMat != null)
        {
            target.runtimeMat.SetFloat(PropOpacity, 0f);
        }

        for (int i = 0; i < target.overlayRenderers.Count; i++)
        {
            Renderer overlay = target.overlayRenderers[i];
            if (overlay != null && overlay.enabled)
            {
                overlay.enabled = false;
            }
        }
        for (int i = 0; i < target.maskOverlayRenderers.Count; i++)
        {
            Renderer maskOv = target.maskOverlayRenderers[i];
            if (maskOv != null && maskOv.enabled)
            {
                maskOv.enabled = false;
            }
        }
    }

    private void FadeAndSetOverlay(TrackedTarget target, bool shouldShow, float dt)
    {
        target.isOccluded = shouldShow;
        float targetAlpha = shouldShow ? 1f : 0f;
        float speed = shouldShow ? fadeInSpeed : fadeOutSpeed;
        target.currentAlpha = Mathf.MoveTowards(target.currentAlpha, targetAlpha, speed * dt);

        bool visible = target.currentAlpha > 0.005f;
        if (target.runtimeMat != null)
        {
            target.runtimeMat.SetFloat(PropOpacity, target.currentAlpha);
            if (target.isPlayer)
            {
                target.runtimeMat.SetColor(PropCoreColor, playerCoreColor);
                target.runtimeMat.SetColor(PropRimColor, playerRimColor);
                target.runtimeMat.SetFloat(PropRimPower, playerRimPower);
            }
        }

        for (int i = 0; i < target.overlayRenderers.Count; i++)
        {
            Renderer overlay = target.overlayRenderers[i];
            Renderer source = i < target.sourceRenderers.Count ? target.sourceRenderers[i] : null;
            if (overlay == null) continue;

            bool enableThis = visible && (source == null || (source.enabled && source.gameObject.activeInHierarchy));
            if (overlay.enabled != enableThis)
            {
                overlay.enabled = enableThis;
            }
        }

        // Mantém as máscaras de equipamento (EXO-MORPH, armas) ativas sempre que o X-Ray do Player estiver ativo
        for (int i = 0; i < target.maskOverlayRenderers.Count; i++)
        {
            Renderer maskOv = target.maskOverlayRenderers[i];
            Renderer maskSrc = i < target.maskSourceRenderers.Count ? target.maskSourceRenderers[i] : null;
            if (maskOv == null) continue;

            bool enableMask = visible && (maskSrc == null || (maskSrc.enabled && maskSrc.gameObject.activeInHierarchy));
            if (maskOv.enabled != enableMask)
            {
                maskOv.enabled = enableMask;
            }
        }
    }

    private Transform FindPlayerTransform()
    {
        PlayerHealth ph = Object.FindFirstObjectByType<PlayerHealth>();
        if (ph != null) return ph.transform;

        GameObject tagged = GameObject.FindGameObjectWithTag("Player");
        return tagged != null ? tagged.transform : null;
    }

    private void DestroyTargetOverlays(TrackedTarget target)
    {
        if (target == null) return;

        for (int i = 0; i < target.overlayRenderers.Count; i++)
        {
            if (target.overlayRenderers[i] != null)
                Destroy(target.overlayRenderers[i].gameObject);
        }
        target.overlayRenderers.Clear();
        target.sourceRenderers.Clear();

        for (int i = 0; i < target.maskOverlayRenderers.Count; i++)
        {
            if (target.maskOverlayRenderers[i] != null)
                Destroy(target.maskOverlayRenderers[i].gameObject);
        }
        target.maskOverlayRenderers.Clear();
        target.maskSourceRenderers.Clear();

        if (target.runtimeMat != null)
        {
            Destroy(target.runtimeMat);
            target.runtimeMat = null;
        }
        if (target.maskOnlyMat != null)
        {
            Destroy(target.maskOnlyMat);
            target.maskOnlyMat = null;
        }
    }

    private void ClearEnemyTargets()
    {
        foreach (var kvp in enemyTargets)
        {
            DestroyTargetOverlays(kvp.Value);
        }
        enemyTargets.Clear();
    }

    private void ClearAllTargets()
    {
        DestroyTargetOverlays(playerTarget);
        playerTarget = null;
        ClearEnemyTargets();
    }
}
