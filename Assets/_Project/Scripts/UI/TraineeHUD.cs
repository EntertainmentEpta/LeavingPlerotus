using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// [Desafio Trainee] HUD de combate nova, montada do zero conforme "img's/d3 - tela final.png":
/// Vida (esq.) | Cura no Traje + Placa de Dash + Contador de Essências (centro) | Ultimate hexagonal (dir.).
/// Substitui a HUD antiga (que é desligada visualmente, sem alterar a lógica do jogo).
/// </summary>
public class TraineeHUD : MonoBehaviour
{
    public static bool Active { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<TraineeHUD>() != null) return;
        if (TraineeUI.Get("HUD/VidaMoldura") == null) return; // sem as artes, mantém a HUD antiga
        var go = new GameObject("[TraineeHUD]");
        DontDestroyOnLoad(go);
        go.AddComponent<TraineeHUD>();
    }

    // Referências de gameplay
    PlayerHealth hp; SuitHealingSystem heal; DashM dash; PlayerUltimate ult; PlayerEssence ess;

    // UI
    Canvas canvas; CanvasGroup group;
    static Sprite white, circle;
    Image hpFill, hpGhost, armorFill; TextMeshProUGUI hpText; float hpShown = 1f, ghostShown = 1f;
    Image healPlate, healFill; TextMeshProUGUI healCount; UIPulse healPulse;
    Image dashPlate; RectTransform dashBars; readonly List<Image[]> dashSlots = new List<Image[]>();
    CanvasGroup ocGroup; RectTransform ocRect; Image ocFill; TextMeshProUGUI ocText; bool ocWasActive; float ocPunch;
    GameObject alertObj; TextMeshProUGUI alertText;
    TextMeshProUGUI essText; RectTransform essTextRt; int lastEss = int.MinValue; float essPunch;
    Image ultReady; TextMeshProUGUI ultText; UIPulse ultPulse;
    float nextScan, nextHide;

    void Awake() { Build(); }

    // ───────────────────────── Construção ─────────────────────────
    void Build()
    {
        if (white == null) white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
        if (circle == null) circle = MakeCircle(64);

        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var sc = gameObject.AddComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        sc.matchWidthOrHeight = 0.5f;
        group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false; group.interactable = false;
        var root = transform;

        // ── VIDA (inferior esquerdo) ──
        var hpRoot = Box(root, "Vida", new Vector2(0, 0), new Vector2(0, 0), new Vector2(30, 40), new Vector2(700, 96));
        var area = Stretch(hpRoot, "Area", null, 44, 24, 50, 24);
        area.color = new Color(0.07f, 0.03f, 0.09f, 0.92f);
        hpGhost = Filled(Stretch(area.rectTransform, "Dano", "HUD/VidaPreenchimento", 0, 0, 0, 0), Image.FillMethod.Horizontal);
        hpGhost.color = new Color(1f, 0.85f, 0.85f, 0.45f);
        hpFill = Filled(Stretch(area.rectTransform, "Preenchimento", "HUD/VidaPreenchimento", 0, 0, 0, 0), Image.FillMethod.Horizontal);
        armorFill = Filled(Stretch(area.rectTransform, "Escudo", null, 0, 0, 0, 0), Image.FillMethod.Horizontal);
        var art = armorFill.rectTransform; art.anchorMin = new Vector2(0, 0.74f); art.anchorMax = Vector2.one;
        armorFill.color = new Color(0.45f, 0.85f, 1f, 0.9f);
        Stretch(hpRoot, "Moldura", "HUD/VidaMoldura", 0, 0, 0, 0);
        hpText = Text(area.rectTransform, "Texto", 22, TextAlignmentOptions.Center);

        // ── CURA NO TRAJE (centro) ──
        healPlate = Img(root, "Cura", "HUD/CuraFundo", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(21, 54), new Vector2(90, 90));
        healFill = Filled(Stretch(healPlate.rectTransform, "Biomassa", null, 20, 31, 20, 31), Image.FillMethod.Horizontal);
        healFill.color = new Color(0.2f, 0.9f, 0.68f, 1f);
        var cap = Stretch(healPlate.rectTransform, "Capsula", "HUD/Cura", 10, 22, 10, 22); cap.preserveAspect = true;
        healCount = Text(healPlate.rectTransform, "Cargas", 18, TextAlignmentOptions.TopRight);
        healCount.rectTransform.offsetMin = new Vector2(4, 4); healCount.rectTransform.offsetMax = new Vector2(-6, -2);
        healPulse = TraineeUI.Pulse(healPlate.gameObject, 0.05f, 4f); healPulse.enabled = false;

        // ── PLACA DE DASH (centro-direita) ──
        dashPlate = Img(root, "Dash", "HUD/DashFundo", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(378, 60), new Vector2(612, 72));
        dashBars = Stretch(dashPlate.rectTransform, "Cargas", null, 96, 15, 72, 15).rectTransform;
        dashBars.GetComponent<Image>().enabled = false;
        var hl = dashBars.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 28; hl.childControlWidth = hl.childControlHeight = true; hl.childForceExpandWidth = hl.childForceExpandHeight = true;

        // ── SOBRECARGA (feedback da esquiva perfeita) ──
        var oc = Img(root, "Sobrecarga", "HUD/BotaoUniversal", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(378, 150), new Vector2(360, 54));
        TraineeUI.Skin(oc, "HUD/BotaoUniversal", true, 12f);
        ocRect = oc.rectTransform;
        ocGroup = oc.gameObject.AddComponent<CanvasGroup>(); ocGroup.alpha = 0f;
        ocText = Text(ocRect, "Texto", 24, TextAlignmentOptions.Center);
        ocText.color = new Color(1f, 0.86f, 0.3f);
        ocFill = Filled(Stretch(ocRect, "Tempo", null, 18, 6, 18, 42), Image.FillMethod.Horizontal);
        ocFill.color = new Color(1f, 0.82f, 0.25f, 0.95f);

        // ── ALERTA DE ESQUIVA ──
        var al = Img(root, "AlertaEsquiva", "HUD/BotaoUniversal", new Vector2(0.5f, 0.35f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 48));
        TraineeUI.Skin(al, "HUD/BotaoUniversal", true, 12f);
        alertObj = al.gameObject;
        alertText = Text(al.rectTransform, "Texto", 22, TextAlignmentOptions.Center);
        alertText.color = new Color(1f, 0.9f, 0.35f);
        TraineeUI.Pulse(alertObj, 0.07f, 9f);
        alertObj.SetActive(false);

        // ── CONTADOR DE ESSÊNCIAS (acima da placa de dash) ──
        var ec = Img(root, "Essencias", "HUD/ContadorEssencias", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(540, 124), new Vector2(190, 38));
        essText = Text(ec.rectTransform, "Valor", 24, TextAlignmentOptions.Right);
        essTextRt = essText.rectTransform;
        essTextRt.anchorMin = new Vector2(0.08f, 0f); essTextRt.anchorMax = new Vector2(0.8f, 1f);
        essText.color = new Color(1f, 0.93f, 0.6f);
        var orb = new GameObject("EssenciaPulsando", typeof(RectTransform), typeof(Image));
        var ort = (RectTransform)orb.transform; ort.SetParent(ec.rectTransform, false);
        ort.anchorMin = ort.anchorMax = new Vector2(0.885f, 0.62f); ort.sizeDelta = new Vector2(30, 30);
        var oimg = orb.GetComponent<Image>(); oimg.sprite = circle; oimg.color = new Color(1f, 0.85f, 0.2f, 0.75f); oimg.raycastTarget = false;
        TraineeUI.Pulse(orb, 0.45f, 4f, 0.6f);

        // ── ULTIMATE (inferior direito) ──
        var ub = Img(root, "Ultimate", "HUD/UltCarregando", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-66, 18), new Vector2(138, 162));
        ub.preserveAspect = true;
        ultReady = Filled(Stretch(ub.rectTransform, "Pronta", "HUD/UltPronta", 0, 0, 0, 0), Image.FillMethod.Vertical);
        ultReady.preserveAspect = true;
        ultReady.fillOrigin = (int)Image.OriginVertical.Bottom;
        ultText = Text(ub.rectTransform, "Texto", 24, TextAlignmentOptions.Bottom);
        ultText.rectTransform.offsetMin = new Vector2(0, -26);
        ultPulse = TraineeUI.Pulse(ub.gameObject, 0.07f, 3.5f); ultPulse.enabled = false;

        TraineeUI.Ensure<UIPopIn>(gameObject);
    }

    // ───────────────────────── Atualização ─────────────────────────
    void Update()
    {
        string scene = SceneManager.GetActiveScene().name;
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + 1f;
            if (hp == null) hp = FindFirstObjectByType<PlayerHealth>();
            if (heal == null) heal = SuitHealingSystem.Instance != null ? SuitHealingSystem.Instance : FindFirstObjectByType<SuitHealingSystem>();
            if (dash == null) dash = FindFirstObjectByType<DashM>();
            if (ult == null) ult = FindFirstObjectByType<PlayerUltimate>();
            if (ess == null) ess = FindFirstObjectByType<PlayerEssence>();
        }

        bool show = hp != null && scene != "MainMenu" && scene != "Menu";
        Active = show;
        canvas.enabled = show;
        if (!show) return;

        if (Time.unscaledTime >= nextHide) { nextHide = Time.unscaledTime + 0.5f; HideLegacyHUD(); }

        bool menuOpen = (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen()) ||
                        (SyntheticBagUI.Instance != null && SyntheticBagUI.Instance.IsOpen()) ||
                        (CraftingUI.Instance != null && CraftingUI.Instance.IsOpen());
        group.alpha = Mathf.MoveTowards(group.alpha, menuOpen ? 0f : 1f, Time.unscaledDeltaTime * 6f);

        float dt = Time.unscaledDeltaTime;
        UpdateHealth(dt); UpdateHeal(); UpdateDash(dt); UpdateEssence(dt); UpdateUlt();
    }

    void UpdateHealth(float dt)
    {
        float target = Mathf.Clamp01((float)hp.currentHealth / Mathf.Max(1, hp.maxHealth));
        hpShown = Mathf.MoveTowards(hpShown, target, dt * 2.5f);
        ghostShown = ghostShown > target ? Mathf.MoveTowards(ghostShown, target, dt * 0.45f) : target;
        hpFill.fillAmount = hpShown; hpGhost.fillAmount = ghostShown;
        // Vida baixa: pulso vermelho
        float low = target < 0.3f ? (Mathf.Sin(Time.unscaledTime * 8f) + 1f) * 0.5f : 0f;
        hpFill.color = Color.Lerp(Color.white, new Color(1f, 0.55f, 0.55f), low);
        armorFill.fillAmount = Mathf.Clamp01((float)hp.CurrentArmor / Mathf.Max(1, hp.maxArmor));
        hpText.text = $"{hp.currentHealth} / {hp.maxHealth}";
    }

    void UpdateHeal()
    {
        if (heal == null) { healPlate.gameObject.SetActive(false); return; }
        healPlate.gameObject.SetActive(true);
        healFill.fillAmount = heal.BiomassNormalized;
        int stored = heal.StoredSlots;
        healCount.text = $"{stored}/{heal.MaxSlots}";
        healCount.color = stored > 0 ? new Color(0.6f, 1f, 0.8f) : new Color(0.7f, 0.7f, 0.75f, 0.8f);
        healPulse.enabled = stored > 0;
    }

    void UpdateDash(float dt)
    {
        if (dash == null) { dashPlate.gameObject.SetActive(false); return; }
        dashPlate.gameObject.SetActive(true);
        int max = Mathf.Max(1, dash.MaxDashes);
        if (dashSlots.Count != max) RebuildDash(max);
        float glow = 0.8f + Mathf.PingPong(Time.unscaledTime * 1.5f, 0.2f);
        for (int i = 0; i < dashSlots.Count; i++)
        {
            bool ready = dash.IsSlotReady(i);
            var s = dashSlots[i];
            s[1].fillAmount = dash.GetSlotProgress(i);
            s[1].color = ready ? Color.white : new Color(0.55f, 0.7f, 0.95f, 0.75f);
            s[2].color = ready ? new Color(glow, glow, 1f, 1f) : new Color(0.6f, 0.6f, 0.7f, 0.8f);
        }

        // Sobrecarga
        bool oc = dash.HasPerfectDodgeCharge;
        if (oc && !ocWasActive) ocPunch = 1f;
        ocWasActive = oc;
        ocPunch = Mathf.MoveTowards(ocPunch, 0f, dt * 2.5f);
        ocGroup.alpha = Mathf.MoveTowards(ocGroup.alpha, oc ? 1f : 0f, dt * 6f);
        ocRect.localScale = Vector3.one * (1f + 0.35f * ocPunch);
        if (oc)
        {
            ocFill.fillAmount = dash.PerfectDodgeChargeProgress;
            ocText.text = $"<b>SOBRECARGA</b>  {dash.PerfectDodgeChargeRemainingTime:F1}s";
            dashPlate.color = Color.Lerp(Color.white, new Color(1f, 0.85f, 0.4f), (Mathf.Sin(Time.unscaledTime * 10f) + 1f) * 0.5f);
        }
        else dashPlate.color = Color.white;

        // Alerta telegrafado
        bool threat = !dash.isDashing && dash.DashesLeft > 0 && dash.IsAnyImminentAttackNearby(out _);
        if (alertObj.activeSelf != threat) alertObj.SetActive(threat);
        if (threat) alertText.text = $"<b>HORA DA ESQUIVA!  [{(dash.dashKey == KeyCode.Space ? "ESPAÇO" : dash.dashKey + " / ESPAÇO")}]</b>";
    }

    void RebuildDash(int count)
    {
        foreach (Transform c in dashBars) Destroy(c.gameObject);
        dashSlots.Clear();
        for (int i = 0; i < count; i++)
        {
            var slot = new GameObject("Carga_" + i, typeof(RectTransform), typeof(LayoutElement));
            slot.transform.SetParent(dashBars, false);
            var bg = Stretch((RectTransform)slot.transform, "Vazio", "HUD/DashVazio", 2, 2, 2, 2);
            var fill = Filled(Stretch((RectTransform)slot.transform, "Enchendo", "HUD/DashEnchendo", 2, 2, 2, 2), Image.FillMethod.Horizontal);
            var frame = Stretch((RectTransform)slot.transform, "Moldura", "HUD/DashMoldura", 0, 0, 0, 0);
            dashSlots.Add(new[] { bg, fill, frame });
        }
    }

    void UpdateEssence(float dt)
    {
        int v = ess != null ? ess.currentEssence : 0;
        if (v != lastEss)
        {
            if (lastEss != int.MinValue) essPunch = 1f;
            lastEss = v;
            essText.text = v.ToString("N0");
        }
        essPunch = Mathf.MoveTowards(essPunch, 0f, dt * 3f);
        essTextRt.localScale = Vector3.one * (1f + 0.3f * essPunch);
    }

    void UpdateUlt()
    {
        if (ult == null) { ultReady.transform.parent.gameObject.SetActive(false); return; }
        ultReady.transform.parent.gameObject.SetActive(true);
        bool ready = ult.IsUltimateReady(), active = ult.IsUltimateActive();
        ultReady.fillAmount = (ready || active) ? 1f : Mathf.Clamp01(ult.GetCooldownProgress());
        ultPulse.enabled = ready || active;
        ultPulse.speed = active ? 9f : 3.5f;
        ultText.text = active ? "<b>ATIVA</b>" : ready ? $"<b>[{ult.EquippedUltimateKey}]</b>" : $"{ult.GetCooldownRemaining():F0}s";
        ultText.color = active ? new Color(1f, 0.9f, 0.4f) : ready ? new Color(1f, 0.6f, 0.8f) : new Color(0.85f, 0.85f, 0.9f, 0.9f);
    }

    // ───────────── Desliga (somente visualmente) a HUD antiga ─────────────
    static readonly string[] legacyCanvases = { "Dash_CanvasHUD", "SuitHealing_CanvasHUD", "Ultimate_CanvasHUD" };
    static readonly string[] legacyContainers = { "HealthBar_Container", "ArmorBarContainer" };

    void HideLegacyHUD()
    {
        foreach (var n in legacyCanvases)
        {
            var go = GameObject.Find(n);
            if (go != null) { var c = go.GetComponent<Canvas>(); if (c != null && c.enabled) c.enabled = false; }
        }
        foreach (var n in legacyContainers)
        {
            var go = GameObject.Find(n);
            if (go == null) continue;
            foreach (var g in go.GetComponentsInChildren<Graphic>(true)) if (g.enabled) g.enabled = false;
        }
        foreach (var o in FindObjectsByType<OrbCounterUI>(FindObjectsSortMode.None))
        {
            var t = o.transform.Find("OrbCounter");
            if (t != null && t.gameObject.activeSelf) t.gameObject.SetActive(false);
        }
    }

    // ───────────────────────── Helpers ─────────────────────────
    static RectTransform Box(Transform p, string n, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(n, typeof(RectTransform));
        var rt = (RectTransform)go.transform; rt.SetParent(p, false);
        rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size;
        return rt;
    }

    static Image Img(Transform p, string n, string key, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var rt = Box(p, n, anchor, pivot, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.raycastTarget = false; img.sprite = white;
        if (key != null) TraineeUI.Skin(img, key);
        return img;
    }

    static Image Stretch(RectTransform p, string n, string key, float l, float b, float r, float t)
    {
        var go = new GameObject(n, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform; rt.SetParent(p, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        var img = go.GetComponent<Image>();
        img.raycastTarget = false; img.sprite = white;
        if (key != null) TraineeUI.Skin(img, key);
        return img;
    }

    static Image Filled(Image img, Image.FillMethod m)
    {
        img.type = Image.Type.Filled; img.fillMethod = m;
        img.fillOrigin = 0; img.fillAmount = 1f;
        return img;
    }

    static TextMeshProUGUI Text(RectTransform p, string n, float size, TextAlignmentOptions align)
    {
        var go = new GameObject(n, typeof(RectTransform));
        var rt = (RectTransform)go.transform; rt.SetParent(p, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var t = go.AddComponent<TextMeshProUGUI>();
        var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Oswald Bold SDF");
        if (font != null) t.font = font;
        t.fontSize = size; t.alignment = align; t.color = TraineeUI.TextoClaro;
        t.raycastTarget = false; t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    static Sprite MakeCircle(int s)
    {
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
    }
}
