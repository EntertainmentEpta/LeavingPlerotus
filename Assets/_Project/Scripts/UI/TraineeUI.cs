using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Skin do Desafio Trainee (Arte/UI). Carrega os sprites de Resources/TraineeUI e
/// oferece animações reutilizáveis. Se um sprite não existir, nada é alterado
/// (o visual antigo permanece como fallback).
/// </summary>
public static class TraineeUI
{
    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

    // Paleta (alto contraste, derivada das artes do desafio)
    public static readonly Color Roxo      = new Color32(0x8E, 0x5B, 0xD9, 0xFF);
    public static readonly Color Azul      = new Color32(0x6C, 0x7C, 0xF5, 0xFF);
    public static readonly Color Ciano     = new Color32(0x2F, 0xC8, 0xE8, 0xFF);
    public static readonly Color Vermelho  = new Color32(0xEE, 0x2A, 0x4A, 0xFF);
    public static readonly Color Painel    = new Color32(0x0A, 0x0D, 0x16, 0xF2);
    public static readonly Color TextoClaro= new Color32(0xE6, 0xEA, 0xF5, 0xFF);

    public static Sprite Get(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (cache.TryGetValue(key, out var s) && s != null) return s;
        s = Resources.Load<Sprite>("TraineeUI/" + key);
        cache[key] = s;
        return s;
    }

    /// <summary>Aplica um sprite. sliced=true usa 9-slice com a borda exibida em borderUnits.</summary>
    public static bool Skin(Image img, string key, bool sliced = false, float borderUnits = 18f, bool preserveAspect = false, bool keepColor = false)
    {
        if (img == null) return false;
        var sp = Get(key);
        if (sp == null) return false;
        img.sprite = sp;
        if (!keepColor) img.color = Color.white;
        if (sliced && sp.border.sqrMagnitude > 0f)
        {
            img.type = Image.Type.Sliced;
            img.fillCenter = true;
            float b = Mathf.Max(sp.border.x, 1f);
            img.pixelsPerUnitMultiplier = b / Mathf.Max(borderUnits, 1f);
        }
        else if (img.type == Image.Type.Sliced || img.type == Image.Type.Tiled)
        {
            img.type = Image.Type.Simple;
        }
        img.preserveAspect = preserveAspect;
        return true;
    }

    /// <summary>Botão universal com os 4 estados (Normal / Hover / Pressed / Disabled) + animação.</summary>
    public static bool SkinButton(Button btn, string normal, string hover = null, string pressed = null, string disabled = null, bool sliced = true, float borderUnits = 14f, bool addHoverAnim = true)
    {
        if (btn == null) return false;
        var img = btn.targetGraphic as Image ?? btn.GetComponent<Image>();
        if (!Skin(img, normal, sliced, borderUnits)) return false;
        btn.targetGraphic = img;
        Sprite h = Get(hover), p = Get(pressed), d = Get(disabled);
        if (h != null || p != null || d != null)
        {
            btn.transition = Selectable.Transition.SpriteSwap;
            var st = btn.spriteState;
            st.highlightedSprite = h; st.selectedSprite = h;
            st.pressedSprite = p != null ? p : h;
            st.disabledSprite = d;
            btn.spriteState = st;
        }
        else
        {
            btn.transition = Selectable.Transition.ColorTint;
            var c = btn.colors;
            c.normalColor = Color.white;
            c.highlightedColor = new Color(1.15f, 1.15f, 1.25f, 1f);
            c.pressedColor = new Color(0.75f, 0.75f, 0.85f, 1f);
            c.disabledColor = new Color(0.45f, 0.45f, 0.5f, 0.7f);
            c.colorMultiplier = 1.2f;
            btn.colors = c;
        }
        if (addHoverAnim) Ensure<UIHoverAnim>(btn.gameObject);
        return true;
    }

    public static T Ensure<T>(GameObject go) where T : Component
    {
        if (go == null) return null;
        var c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }

    public static UIPulse Pulse(GameObject go, float scale = 0.06f, float speed = 3f, float alpha = 0f)
    {
        var p = Ensure<UIPulse>(go);
        if (p == null) return null;
        p.scaleAmount = scale; p.speed = speed; p.alphaAmount = alpha;
        return p;
    }

    public static void PopIn(GameObject go) { var p = Ensure<UIPopIn>(go); if (p != null) p.Play(); }

    /// <summary>Cria uma Image filha esticada (moldura/fundo) atrás ou na frente do conteúdo.</summary>
    public static Image AddLayer(Transform parent, string key, bool sliced, float borderUnits = 18f, bool behind = true, Vector2 pad = default)
    {
        if (parent == null || Get(key) == null) return null;
        var go = new GameObject("TraineeSkin_" + key.Replace('/', '_'), typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = -pad; rt.offsetMax = pad;
        if (behind) rt.SetAsFirstSibling(); else rt.SetAsLastSibling();
        var img = go.GetComponent<Image>();
        img.raycastTarget = false;
        Skin(img, key, sliced, borderUnits);
        return img;
    }

    public static string TierSlot(ItemTier t)
    {
        switch (t)
        {
            case ItemTier.Uncommon:  return "Infusao/SlotIncomum";
            case ItemTier.Rare:      return "Infusao/SlotRaro";
            case ItemTier.Legendary: return "Infusao/SlotLendario";
            default:                 return "Infusao/SlotComum";
        }
    }

    public static string RaritySlot(int tierIndex)
    {
        switch (tierIndex)
        {
            case 0: return "Infusao/SlotComum";
            case 1: return "Infusao/SlotIncomum";
            case 2: return "Infusao/SlotRaro";
            case 3: return "Infusao/SlotEpico";
            default: return "Infusao/SlotLendario";
        }
    }
}

/// <summary>Pulso contínuo de escala/alpha (tempo não escalado: funciona com o jogo pausado).</summary>
public class UIPulse : MonoBehaviour
{
    public float scaleAmount = 0.06f, speed = 3f, alphaAmount = 0f;
    Vector3 baseScale; CanvasGroup cg; bool init;
    void OnEnable() { if (!init) { baseScale = transform.localScale; init = true; } }
    void OnDisable() { if (init) transform.localScale = baseScale; if (cg) cg.alpha = 1f; }
    void Update()
    {
        float s = (Mathf.Sin(Time.unscaledTime * speed) + 1f) * 0.5f;
        transform.localScale = baseScale * (1f + s * scaleAmount);
        if (alphaAmount > 0f)
        {
            if (!cg) cg = TraineeUI.Ensure<CanvasGroup>(gameObject);
            cg.alpha = 1f - s * alphaAmount;
        }
    }
}

/// <summary>Hover/press com escala suave.</summary>
public class UIHoverAnim : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    public float hoverScale = 1.05f, pressScale = 0.95f;
    Vector3 baseScale; float target = 1f, cur = 1f; bool init, over;
    void Awake() { baseScale = transform.localScale; init = true; }
    void OnDisable() { if (init) { cur = target = 1f; transform.localScale = baseScale; } }
    bool Interactable() { var s = GetComponent<Selectable>(); return s == null || s.IsInteractable(); }
    public void OnPointerEnter(PointerEventData e) { over = true; if (Interactable()) target = hoverScale; }
    public void OnPointerExit(PointerEventData e) { over = false; target = 1f; }
    public void OnPointerDown(PointerEventData e) { if (Interactable()) target = pressScale; }
    public void OnPointerUp(PointerEventData e) { target = over && Interactable() ? hoverScale : 1f; }
    void Update()
    {
        if (Mathf.Approximately(cur, target)) return;
        cur = Mathf.MoveTowards(cur, target, Time.unscaledDeltaTime * 1.6f);
        transform.localScale = baseScale * cur;
    }
}

/// <summary>Entrada animada (fade + escala) sempre que o objeto é ativado.</summary>
public class UIPopIn : MonoBehaviour
{
    public float duration = 0.2f, fromScale = 0.9f;
    CanvasGroup cg; float t = 1f; Vector3 baseScale; bool init;
    void Awake() { baseScale = transform.localScale; init = true; cg = TraineeUI.Ensure<CanvasGroup>(gameObject); }
    void OnEnable() { Play(); }
    public void Play()
    {
        if (!init) Awake();
        if (t >= 1f) baseScale = transform.localScale; // respeita a escala atual definida pelo jogo
        t = 0f; Apply(0f);
    }
    void Update() { if (t >= 1f) return; t = Mathf.Min(1f, t + Time.unscaledDeltaTime / Mathf.Max(0.01f, duration)); Apply(t); }
    void Apply(float k)
    {
        float e = 1f - Mathf.Pow(1f - k, 3f);
        transform.localScale = baseScale * Mathf.Lerp(fromScale, 1f, e);
        if (cg) cg.alpha = e;
    }
}

/// <summary>
/// Responsividade para qualquer monitor de PC: ajusta todos os CanvasScaler
/// (ultrawide 21:9/32:9 → casa pela altura; 16:10/4:3 → casa pela largura).
/// </summary>
public class ResponsiveCanvasGuard : MonoBehaviour
{
    int lastW, lastH, lastCount; float next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("[ResponsiveCanvasGuard]");
        go.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(go);
        go.AddComponent<ResponsiveCanvasGuard>();
    }

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 1f;
        var scalers = FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None);
        if (Screen.width == lastW && Screen.height == lastH && scalers.Length == lastCount) return;
        lastW = Screen.width; lastH = Screen.height; lastCount = scalers.Length;
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        foreach (var s in scalers)
        {
            if (s.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) continue;
            if (s.screenMatchMode != CanvasScaler.ScreenMatchMode.MatchWidthOrHeight) continue;
            float refAspect = s.referenceResolution.x / Mathf.Max(1f, s.referenceResolution.y);
            s.matchWidthOrHeight = aspect >= refAspect ? 1f : 0f;
        }
    }
}
