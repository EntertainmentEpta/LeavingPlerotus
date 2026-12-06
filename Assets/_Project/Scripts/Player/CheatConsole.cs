using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System.Collections;
using System.Collections.Generic;

public class CheatConsole : MonoBehaviour
{
    public static CheatConsole Instance { get; private set; }


    // Cheats liberados só no editor e na Development Build. Na build final: travados (só o seed funciona).
    public static bool CheatsAllowed
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return true;
#else
            return false;
#endif
        }
    }

    [Header("UI do Console")]
    [Tooltip("Arraste o objeto CheatConsole_Input aqui do seu Canvas")]
    public TMP_InputField consoleInput; 
    
    [Header("Referências do Player")]
    [Tooltip("O Animator do personagem onde vai tocar o breakdance")]
    public Animator playerAnimator; 
    
    // Propriedade estática global para sabermos se o console tá aberto ou fechado
    private static bool _isOpen = false;
    public static bool IsOpen
    {
        get => _isOpen;
        private set => _isOpen = value;
    }

    private bool isConsoleActive = false;

    // ── Painel Secreto de Comandos (Dev Cheat Sheet) ─────────────────────────
    private GameObject secretCanvasGO;
    private GameObject secretPanelGO;
    private ScrollRect secretScrollRect;
    private GameObject fallbackCanvasGO;
    private bool isSecretPanelOpen = false;

    private struct CheatEntry
    {
        public string category;
        public string command;
        public string aliases;
        public string description;
        public string executePayload;
    }

    private static readonly List<CheatEntry> SecretCheats = new List<CheatEntry>
    {
        // ⭐ ORÁCULO EPTINHO (MASTER)
        new CheatEntry
        {
            category = "⭐ ORÁCULO EPTINHO (COMPLETO)",
            command = "desbloquear tudo do eptinho",
            aliases = "unlock eptinho, eptinho, tudo eptinho, bestiario, itens",
            description = "⭐ DESBLOQUEIA TUDO: Libera 100% dos Monstros válidos no Bestiário E 100% dos Itens e Minérios no Catálogo com atributos decodificados!",
            executePayload = "desbloquear tudo do eptinho"
        },
        // 💎 Economia & Materiais
        new CheatEntry { category = "💎 ECONOMIA & MATERIAIS", command = "recursos", aliases = "giveall, allitems, cheats", description = "Adiciona +999 de todos os itens, minérios e materiais à base.", executePayload = "recursos" },
        new CheatEntry { category = "💎 ECONOMIA & MATERIAIS", command = "orbs", aliases = "money", description = "Adiciona +99.999 Orbs à carteira do jogador para compras e upgrades.", executePayload = "orbs" },
        new CheatEntry { category = "💎 ECONOMIA & MATERIAIS", command = "unlockall", aliases = "equip", description = "Destrava todas as melhorias da nave e todas as 10 sinergias.", executePayload = "unlockall" },
        new CheatEntry { category = "💎 ECONOMIA & MATERIAIS", command = "door", aliases = "porta, lab, opendoor, abrirporta", description = "Conserta o mecanismo e abre a porta do laboratório da nave.", executePayload = "door" },

        // ✨ Sinergias & Lore
        new CheatEntry { category = "✨ SINERGIAS & LORE", command = "sinergias", aliases = "synergies, synergy, mapa, unlocksynergies", description = "Cataloga e revela todas as 10 sinergias no Mapa Cósmico [M].", executePayload = "sinergias" },
        new CheatEntry { category = "✨ SINERGIAS & LORE", command = "unlocklore", aliases = "escrituras, scriptures, caderno, livro, journal", description = "Destrava todas as 18 escrituras e blueprints e abre o Caderno.", executePayload = "unlocklore" },
        new CheatEntry { category = "✨ SINERGIAS & LORE", command = "resetcaderno", aliases = "resetlivro, resetbook", description = "Reseta o caderno para testar a coleta no chão da Safe Room.", executePayload = "resetcaderno" },
        new CheatEntry { category = "✨ SINERGIAS & LORE", command = "limparescrituras", aliases = "clearscriptures, clearlore", description = "Reseta todas as escrituras coletadas para páginas em branco.", executePayload = "limparescrituras" },

        // ⚔️ Combate, Dano & Atributos
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "armas", aliases = "weapons, allweapons, liberararmas, unlockweapons", description = "Desbloqueia permanentemente todas as armas no Expositor (Adaga de Quartzo, Talhador, Ressonadora e Glaive).", executePayload = "armas" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "arma pistola", aliases = "pistola, gun, ressonadora", description = "Equipa a Ressonadora diretamente na mão do personagem.", executePayload = "arma pistola" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "arma machado", aliases = "machado, axe, talhador", description = "Equipa o Talhador diretamente na mão do personagem.", executePayload = "arma machado" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "arma adaga", aliases = "adaga, dagger, quartzo", description = "Equipa a Adaga de Quartzo diretamente na mão do personagem.", executePayload = "arma adaga" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "arma glaive", aliases = "glaive, boomerang, bumerangue", description = "Equipa a Glaive diretamente na mão do personagem.", executePayload = "arma glaive" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "arma exomorph", aliases = "exomorph, exo, exoburrow", description = "Equipa o exoesqueleto EXO-MORPH nas costas do personagem.", executePayload = "arma exomorph" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "forca 10", aliases = "dano [X], str [X], strength [X]", description = "Multiplica o dano base por 10x (aceita qualquer valor: ex: forca 5, forca 50).", executePayload = "forca 10" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "heal", aliases = "vida, curar, god", description = "Restaura instantaneamente toda a vida e armadura do jogador ao máximo.", executePayload = "heal" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "biomassa", aliases = "biomass, bio, fullbio", description = "Enche a Biomassa do traje para 100% (libera a cura no [Q]).", executePayload = "biomassa" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "poison", aliases = "veneno", description = "Ativa o efeito Tier 4 Veneno (dano contínuo verde nos inimigos).", executePayload = "poison" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "thorns", aliases = "espinhos, espinho", description = "Concede +20 de dano refletido por espinhos contra qualquer atacante.", executePayload = "thorns" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "pact", aliases = "pacto, mercador", description = "Alterna o visual das garras corrompidas do Pacto do Mercador.", executePayload = "pact" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "aim", aliases = "mira", description = "Alterna o modo de mira entre Mouse (padrão) e WASD.", executePayload = "aim" },

        // 👾 Inimigos, Spawns & Boss
        new CheatEntry { category = "👾 INIMIGOS, SPAWNS & BOSS", command = "killall", aliases = "-", description = "Elimina todos os inimigos da sala atual instantaneamente.", executePayload = "killall" },
        new CheatEntry { category = "👾 INIMIGOS, SPAWNS & BOSS", command = "boss", aliases = "loadboss, gotoboss", description = "Força o round do boss e teleporta direto para a arena do Boss.", executePayload = "boss" },
        new CheatEntry { category = "👾 INIMIGOS, SPAWNS & BOSS", command = "bosssolo", aliases = "soloboss, bosstest, solo", description = "Teleporta para o Boss em modo Solo (sem minions nem spawners).", executePayload = "bosssolo" },
        new CheatEntry { category = "👾 INIMIGOS, SPAWNS & BOSS", command = "allmobs", aliases = "spawnall, mobs, bichos, showcase", description = "Spawna 1 de cada tipo de mob na sala atual imediatamente.", executePayload = "allmobs" },
        new CheatEntry { category = "👾 INIMIGOS, SPAWNS & BOSS", command = "togglemobs", aliases = "normalmobs", description = "Alterna entre spawn normal e modo Todos os Mobs.", executePayload = "togglemobs" },
        new CheatEntry { category = "👾 INIMIGOS, SPAWNS & BOSS", command = "rebirth", aliases = "eliterebirth, rebirthelite, renascer", description = "Alterna o Modo Renascimento Elite 100% (todo mob morto renasce Elite com drops T2-T4).", executePayload = "rebirth" },
        new CheatEntry { category = "⚔️ COMBATE, DANO & ATRIBUTOS", command = "sinfonia", aliases = "chaos, pactchaos, pactcaos", description = "Alterna o Pacto A Sinfonia do Caos (+20% drops, +Elites, +35% renascer elite).", executePayload = "sinfonia" },
        new CheatEntry { category = "👾 INIMIGOS, SPAWNS & BOSS", command = "endless", aliases = "-", description = "Alterna o Modo Endless (fases infinitas sem encerrar no chefe).", executePayload = "endless" },
        new CheatEntry { category = "👾 INIMIGOS, SPAWNS & BOSS", command = "setmutation <nome>", aliases = "mutacao, mutation", description = "Força uma Mutação do Abismo no Endless (gigantismo, fissura, esporos, elites, frenesi, caos, fortuna).", executePayload = "setmutation gigantismo" },
        new CheatEntry { category = "⚡ MISCELÂNEA & SISTEMA", command = "seed:TESTE1", aliases = "seed (sozinho mostra a seed ativa)", description = "Define a Seed da próxima run (mesma Seed = mesmo mapa e mesmas ondas). Use na Base, antes da porta.", executePayload = "seed:TESTE1" },

        // ⭐ Efeitos Lendários T4
        new CheatEntry { category = "⭐ EFEITOS LENDÁRIOS T4", command = "supergun", aliases = "superpistola, maxgun, godgun", description = "MODO DEUS DA PISTOLA: Equipa a arma com 100% Multishot (6 tiros em leque), Piercing 5, Ricochete, Alcance 50m, Dano 75 e Homing!", executePayload = "supergun" },
        new CheatEntry { category = "⭐ EFEITOS LENDÁRIOS T4", command = "t4 dash", aliases = "dash, dashboom", description = "Concede o item Tier 4 Dash Explosivo (04sb) para testar explosões ao dar dash.", executePayload = "t4 dash" },
        new CheatEntry { category = "⭐ EFEITOS LENDÁRIOS T4", command = "t4 aimbot", aliases = "aimbot, homing, autoaim", description = "Concede o item Tier 4 Pistola Teleguiada (03cw) para tiros perseguirem inimigos.", executePayload = "t4 aimbot" },
        new CheatEntry { category = "⭐ EFEITOS LENDÁRIOS T4", command = "t4", aliases = "allt4, tier4", description = "Concede todos os itens lendários Tier 4 de uma vez no inventário.", executePayload = "t4" },

        // 🧪 Teste Rápido de Fusões & Sinergias (Sem Reiniciar)
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "clearinv", aliases = "limparinv, emptyinv", description = "Esvazia todos os 10 slots da mochila instantaneamente para novos testes.", executePayload = "clearinv" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 1", aliases = "combo 1", description = "Chuva de Lâminas (Goblin + SharpBlur).", executePayload = "fusao 1" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 2", aliases = "combo 2", description = "Parede Intransponível (+30 Armadura / Golem + Sentinela).", executePayload = "fusao 2" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 3", aliases = "combo 3", description = "Corte Congelante (Cristalus + SharpBlur).", executePayload = "fusao 3" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 4", aliases = "combo 4", description = "Assassino Fantasma (Aranha + Pedra Mágica).", executePayload = "fusao 4" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 5", aliases = "combo 5", description = "Domínio de Espaço (Totem + Watcher).", executePayload = "fusao 5" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 6", aliases = "combo 6", description = "Tempestade Focada (Tuner + Shard Swarm).", executePayload = "fusao 6" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 7", aliases = "combo 7", description = "Aura Espinhosa (Peixe + Cristalus).", executePayload = "fusao 7" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 8", aliases = "combo 8", description = "Fuga Explosiva (Totem + Goblin).", executePayload = "fusao 8" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 9", aliases = "combo 9", description = "Berserker Imortal (4 Itens: Golem T4 + Bismutado + Istar + Aranha).", executePayload = "fusao 9" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 10", aliases = "combo 10", description = "Veneno Corrosivo (Peixe + Aranha).", executePayload = "fusao 10" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 11", aliases = "combo 11", description = "Baluarte de Obsidiana (+40 Armadura / Golem T2 + Pedra Mágica).", executePayload = "fusao 11" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 18", aliases = "combo 18", description = "Fortaleza de Titânio (+30 Armadura / Sentinela + Totem).", executePayload = "fusao 18" },
        new CheatEntry { category = "🧪 TESTE DE FUSÕES (SEM REINICIAR)", command = "fusao 21", aliases = "combo 21", description = "A Ascensão: Modo Deus (+100 Armadura / 4x Lendários T4).", executePayload = "fusao 21" },

        // ⚡ Miscelânea & Sistema
        new CheatEntry { category = "⚡ MISCELÂNEA & SISTEMA", command = "help", aliases = "ajuda, comandos, commands, secret, ?", description = "Abre esta lista secreta de comandos do desenvolvedor [F1].", executePayload = "help" },
        new CheatEntry { category = "⚡ MISCELÂNEA & SISTEMA", command = "reset", aliases = "novojogo, newgame, resetall, resetsave", description = "Reinicia a jornada do zero, limpando o save persistente.", executePayload = "reset" },
        new CheatEntry { category = "⚡ MISCELÂNEA & SISTEMA", command = "EPTA", aliases = "-", description = "Toca a lendária animação de Breakdance do personagem!", executePayload = "EPTA" },
    };

    // Scripts para congelar o jogador
    private PlayerM movementScript;
    private PrimaryAttackKnife attackScript;
    private DashM dashScript;
    private PlayerInteraction interactionScript;
    private Player_WeaponManager weaponManagerScript;

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
    }

    void Start()
    {
        movementScript = GetComponent<PlayerM>() ?? GetComponentInChildren<PlayerM>();
        attackScript = GetComponent<PrimaryAttackKnife>() ?? GetComponentInChildren<PrimaryAttackKnife>();
        dashScript = GetComponent<DashM>() ?? GetComponentInChildren<DashM>();
        interactionScript = GetComponent<PlayerInteraction>() ?? GetComponentInChildren<PlayerInteraction>();
        weaponManagerScript = GetComponent<Player_WeaponManager>() ?? GetComponentInChildren<Player_WeaponManager>();

        if (playerAnimator == null)
        {
            playerAnimator = GetComponentInChildren<Animator>();
        }

        if (consoleInput == null)
        {
            FindConsoleInput();
        }

        // Garante que comece invisível
        if (consoleInput != null)
        {
            consoleInput.gameObject.SetActive(false);
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (secretCanvasGO != null)
        {
            Destroy(secretCanvasGO);
        }
        if (fallbackCanvasGO != null)
        {
            Destroy(fallbackCanvasGO);
        }
    }

    private void EnsureEventSystem()
    {
        if (EventSystem.current == null)
        {
            EventSystem es = Object.FindFirstObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esObj = new GameObject("EventSystem_CheatConsoleAuto");
                esObj.AddComponent<EventSystem>();
                esObj.AddComponent<StandaloneInputModule>();
            }
        }
    }

    private void CreateFallbackConsoleUI()
    {
        EnsureEventSystem();

        if (fallbackCanvasGO != null)
        {
            fallbackCanvasGO.SetActive(true);
            return;
        }

        fallbackCanvasGO = new GameObject("CheatConsole_FallbackCanvas");
        DontDestroyOnLoad(fallbackCanvasGO);

        Canvas canvas = fallbackCanvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999;

        CanvasScaler scaler = fallbackCanvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        fallbackCanvasGO.AddComponent<GraphicRaycaster>();

        // Barra inferior centralizada
        GameObject barObj = new GameObject("ConsoleBar");
        barObj.transform.SetParent(fallbackCanvasGO.transform, false);

        RectTransform br = barObj.AddComponent<RectTransform>();
        br.anchorMin = new Vector2(0.5f, 0f);
        br.anchorMax = new Vector2(0.5f, 0f);
        br.pivot = new Vector2(0.5f, 0f);
        br.anchoredPosition = new Vector2(0f, 35f);
        br.sizeDelta = new Vector2(900f, 56f);

        Image barBg = barObj.AddComponent<Image>();
        barBg.color = new Color(0.05f, 0.08f, 0.14f, 0.96f);

        Outline outline = barObj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0.9f, 1f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);

        // Prefixo "💻 CHEAT >"
        GameObject prefixObj = new GameObject("Prefix");
        prefixObj.transform.SetParent(barObj.transform, false);
        RectTransform pr = prefixObj.AddComponent<RectTransform>();
        pr.anchorMin = new Vector2(0f, 0f);
        pr.anchorMax = new Vector2(0f, 1f);
        pr.pivot = new Vector2(0f, 0.5f);
        pr.anchoredPosition = new Vector2(16f, 0f);
        pr.sizeDelta = new Vector2(125f, 0f);

        TextMeshProUGUI prefixTxt = prefixObj.AddComponent<TextMeshProUGUI>();
        prefixTxt.text = "💻 CHEAT >";
        prefixTxt.fontSize = 17f;
        prefixTxt.fontStyle = FontStyles.Bold;
        prefixTxt.color = new Color(0f, 0.95f, 1f);
        prefixTxt.alignment = TextAlignmentOptions.MidlineLeft;

        // Container Input
        GameObject inputObj = new GameObject("InputField");
        inputObj.transform.SetParent(barObj.transform, false);
        RectTransform ir = inputObj.AddComponent<RectTransform>();
        ir.anchorMin = new Vector2(0f, 0f);
        ir.anchorMax = new Vector2(1f, 1f);
        ir.offsetMin = new Vector2(145f, 8f);
        ir.offsetMax = new Vector2(-130f, -8f);

        TMP_InputField inputField = inputObj.AddComponent<TMP_InputField>();

        // Text
        GameObject textObj = new GameObject("Text");
        textObj.transform.SetParent(inputObj.transform, false);
        RectTransform tr = textObj.AddComponent<RectTransform>();
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.sizeDelta = Vector2.zero;

        TextMeshProUGUI textComp = textObj.AddComponent<TextMeshProUGUI>();
        textComp.fontSize = 16f;
        textComp.color = Color.white;
        textComp.alignment = TextAlignmentOptions.MidlineLeft;
        inputField.textComponent = textComp;

        // Placeholder
        GameObject phObj = new GameObject("Placeholder");
        phObj.transform.SetParent(inputObj.transform, false);
        RectTransform phr = phObj.AddComponent<RectTransform>();
        phr.anchorMin = Vector2.zero;
        phr.anchorMax = Vector2.one;
        phr.sizeDelta = Vector2.zero;

        TextMeshProUGUI phComp = phObj.AddComponent<TextMeshProUGUI>();
        phComp.text = "Digite o comando cheat aqui... (ex: armas, glaive, heal) [Enter]";
        phComp.fontSize = 15f;
        phComp.fontStyle = FontStyles.Italic;
        phComp.color = new Color(0.6f, 0.7f, 0.8f, 0.6f);
        phComp.alignment = TextAlignmentOptions.MidlineLeft;
        inputField.placeholder = phComp;

        // Ao pressionar Enter no InputField
        inputField.onSubmit.AddListener((val) =>
        {
            if (!string.IsNullOrWhiteSpace(val))
            {
                CheckConsoleCommand(val);
            }
        });

        // Botão ENVIAR
        GameObject sendBtnObj = new GameObject("BtnSend");
        sendBtnObj.transform.SetParent(barObj.transform, false);
        RectTransform sbr = sendBtnObj.AddComponent<RectTransform>();
        sbr.anchorMin = new Vector2(1f, 0.5f);
        sbr.anchorMax = new Vector2(1f, 0.5f);
        sbr.pivot = new Vector2(1f, 0.5f);
        sbr.anchoredPosition = new Vector2(-12f, 0f);
        sbr.sizeDelta = new Vector2(105f, 38f);

        Image sendImg = sendBtnObj.AddComponent<Image>();
        sendImg.color = new Color(0.12f, 0.55f, 0.35f, 0.95f);

        Outline sendOutline = sendBtnObj.AddComponent<Outline>();
        sendOutline.effectColor = new Color(0.2f, 0.9f, 0.5f, 0.8f);
        sendOutline.effectDistance = new Vector2(1f, -1f);

        Button sendBtn = sendBtnObj.AddComponent<Button>();
        sendBtn.onClick.AddListener(() =>
        {
            if (consoleInput != null && !string.IsNullOrWhiteSpace(consoleInput.text))
            {
                CheckConsoleCommand(consoleInput.text);
            }
        });

        GameObject sendTxtObj = new GameObject("Text");
        sendTxtObj.transform.SetParent(sendBtnObj.transform, false);
        RectTransform str = sendTxtObj.AddComponent<RectTransform>();
        str.anchorMin = Vector2.zero;
        str.anchorMax = Vector2.one;
        str.sizeDelta = Vector2.zero;

        TextMeshProUGUI sendTxt = sendTxtObj.AddComponent<TextMeshProUGUI>();
        sendTxt.text = "ENVIAR";
        sendTxt.fontSize = 13f;
        sendTxt.fontStyle = FontStyles.Bold;
        sendTxt.color = Color.white;
        sendTxt.alignment = TextAlignmentOptions.Center;

        consoleInput = inputField;
    }

    private IEnumerator FocusInputNextFrame()
    {
        yield return null;
        if (consoleInput != null)
        {
            EnsureEventSystem();
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(consoleInput.gameObject);
            }
            consoleInput.Select();
            consoleInput.ActivateInputField();
        }
    }

    private void FindConsoleInput()
    {
        TMP_InputField[] inputs = Resources.FindObjectsOfTypeAll<TMP_InputField>();
        foreach (var input in inputs)
        {
            if (input.name == "CheatConsole_Input" && input.gameObject.scene.isLoaded)
            {
                consoleInput = input;
                break;
            }
        }

        if (consoleInput == null)
        {
            Debug.LogWarning("🔍 CHEAT: Não foi possível encontrar 'CheatConsole_Input' na cena ativa atual.");
        }
    }

    void Update()
    {

        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        // Se a lista secreta está aberta e o usuário aperta ESC, fecha ela
        if (isSecretPanelOpen && Input.GetKeyDown(KeyCode.Escape))
        {
            CloseSecretCheatPanel();
            return;
        }

        // Atalho secreto de Desenvolvedor: F1 (direto ou com Ctrl + Shift) abre/fecha a lista visual secreta (Apenas Editor)
        if (CheatsAllowed && (Input.GetKeyDown(KeyCode.F1) || (ctrl && shift && Input.GetKeyDown(KeyCode.F1))))
        {
            ToggleSecretCheatPanel();
            return;
        }

        // Se o console está aberto e o jogador aperta ESC, fecha o console
        if (isConsoleActive && Input.GetKeyDown(KeyCode.Escape))
        {
            Debug.Log("🔍 CHEAT: Tecla ESC pressionada! Fechando console.");
            ToggleConsole();
            return;
        }

        // Abrir / Alternar o console de texto:
        // Tecla ` (BackQuote / Aspas / Crase ao lado do 1) OU F12 OU Ctrl + Shift + C OU Ctrl + / OU Ctrl + ;
        bool openConsoleTriggered = Input.GetKeyDown(KeyCode.BackQuote) ||
                                    Input.GetKeyDown(KeyCode.F12) ||
                                    (ctrl && shift && Input.GetKeyDown(KeyCode.C)) ||
                                    (ctrl && (Input.GetKeyDown(KeyCode.Slash) || Input.GetKeyDown(KeyCode.KeypadDivide) || Input.GetKeyDown(KeyCode.Semicolon)));

        if (openConsoleTriggered)
        {
            Debug.Log("🔍 CHEAT: Atalho do console acionado!");
            if (consoleInput == null)
            {
                FindConsoleInput();
            }
            ToggleConsole();
            return;
        }

        // Se o console está aberto e ele dá um Enter
        if (isConsoleActive && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            Debug.Log("🔍 CHEAT: Tecla 'Enter' pressionada com o painel aberto!");
            if (consoleInput != null)
            {
                Debug.Log($"🔍 CHEAT: A caixa de texto no momento do clique estava com o valor: '{consoleInput.text}'");
                CheckConsoleCommand(consoleInput.text);
            }
            else
            {
                Debug.LogError("🚨 CHEAT ERROR: O componente 'consoleInput' está NULL! Você não arrastou ele no Inspector.");
            }
        }

    }

    private void UpdateOpenState()
    {
        IsOpen = isConsoleActive || isSecretPanelOpen;
    }

    private void FreezePlayer(bool freeze)
    {
        if (movementScript != null) movementScript.enabled = !freeze;
        if (attackScript != null) attackScript.enabled = !freeze;
        if (dashScript != null) dashScript.enabled = !freeze;
        if (interactionScript != null) interactionScript.enabled = !freeze;
        if (weaponManagerScript != null) weaponManagerScript.enabled = !freeze;

        // Congela fisicamente (zera velocidade) para ele não deslizar
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null && freeze) rb.linearVelocity = Vector3.zero;
    }

    void ToggleConsole()
    {
        if (consoleInput == null)
        {
            FindConsoleInput();
            if (consoleInput == null)
            {
                CreateFallbackConsoleUI();
            }
        }

        if (consoleInput == null) return;

        isConsoleActive = !isConsoleActive; // Inverte o estado
        UpdateOpenState();
        
        // Ativa ou desativa a telinha do console (ou a barra container se for o fallback)
        if (fallbackCanvasGO != null)
        {
            fallbackCanvasGO.SetActive(isConsoleActive);
        }
        else
        {
            consoleInput.gameObject.SetActive(isConsoleActive);
        }

        // Se a Bolsa Sintética / Inventário estiver aberto por engano, fecha-o
        if (isConsoleActive && SyntheticBagUI.Instance != null)
        {
            SyntheticBagUI.Instance.CloseBag();
        }

        FreezePlayer(isConsoleActive || isSecretPanelOpen);
        
        if (isConsoleActive)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            consoleInput.text = ""; 
            StartCoroutine(FocusInputNextFrame());
            Debug.Log("🔍 CHEAT: Console ABERTO, cursor liberado e focado para digitação.");
        }
        else
        {
            if (!isSecretPanelOpen)
            {
                Cursor.visible = false;
                Cursor.lockState = CursorLockMode.Locked;
                FreezePlayer(false);
            }
            Debug.Log("🔍 CHEAT: Console FECHADO.");
        }
    }

    // ─── GESTÃO DO PAINEL SECRETO DE COMANDOS ────────────────────────────────
    public void OpenSecretCheatPanel()
    {
        EnsureEventSystem();

        if (secretCanvasGO == null)
        {
            BuildSecretCheatPanelUI();
        }

        isSecretPanelOpen = true;
        UpdateOpenState();

        if (secretCanvasGO != null) secretCanvasGO.SetActive(true);

        // Se a bolsa sintética estiver aberta por engano, fecha
        if (SyntheticBagUI.Instance != null)
        {
            SyntheticBagUI.Instance.CloseBag();
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        FreezePlayer(true);

        Canvas.ForceUpdateCanvases();
        if (secretScrollRect != null)
        {
            secretScrollRect.verticalNormalizedPosition = 1f;
        }

        LogAllCheatsToConsole();
    }

    public void CloseSecretCheatPanel()
    {
        isSecretPanelOpen = false;
        UpdateOpenState();

        if (secretCanvasGO != null) secretCanvasGO.SetActive(false);

        if (!isConsoleActive)
        {
            FreezePlayer(false);
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
        }
    }

    public void ToggleSecretCheatPanel()
    {
        if (isSecretPanelOpen)
            CloseSecretCheatPanel();
        else
            OpenSecretCheatPanel();
    }

    public void ExecuteFromSecretPanel(string payload)
    {
        Debug.Log($"🔒 [SECRET CHEAT] Executando pelo painel: '{payload}'");
        CheckConsoleCommand(payload, closeConsoleAfter: false);
    }

    private void LogAllCheatsToConsole()
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.AppendLine("==================================================================");
        sb.AppendLine("🔒 [DEV SECRETO] MANUAL DE COMANDOS DO CHEAT CONSOLE");
        sb.AppendLine("==================================================================");
        string curCat = "";
        foreach (var c in SecretCheats)
        {
            if (c.category != curCat)
            {
                curCat = c.category;
                sb.AppendLine($"\n--- {curCat} ---");
            }
            sb.AppendLine($"• {c.command,-12} [{c.aliases}] -> {c.description}");
        }
        sb.AppendLine("==================================================================");
        Debug.Log(sb.ToString());
    }

    private void BuildSecretCheatPanelUI()
    {
        // 1. Canvas principal
        secretCanvasGO = new GameObject("SecretCheatPanelCanvas");
        DontDestroyOnLoad(secretCanvasGO);

        Canvas canvas = secretCanvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9998;

        CanvasScaler scaler = secretCanvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        secretCanvasGO.AddComponent<GraphicRaycaster>();

        // 2. Dimmer de fundo (bloqueia cliques no jogo)
        GameObject dimmer = new GameObject("Dimmer");
        dimmer.transform.SetParent(secretCanvasGO.transform, false);
        RectTransform dr = dimmer.AddComponent<RectTransform>();
        dr.anchorMin = Vector2.zero;
        dr.anchorMax = Vector2.one;
        dr.sizeDelta = Vector2.zero;

        Image dimImg = dimmer.AddComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.72f);

        Button dimBtn = dimmer.AddComponent<Button>();
        dimBtn.onClick.AddListener(CloseSecretCheatPanel);

        // 3. Janela Principal (Painel)
        secretPanelGO = new GameObject("SecretWindow");
        secretPanelGO.transform.SetParent(secretCanvasGO.transform, false);

        RectTransform pr = secretPanelGO.AddComponent<RectTransform>();
        pr.anchorMin = new Vector2(0.5f, 0.5f);
        pr.anchorMax = new Vector2(0.5f, 0.5f);
        pr.pivot = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = new Vector2(1060f, 740f);

        Image bg = secretPanelGO.AddComponent<Image>();
        bg.color = new Color(0.04f, 0.06f, 0.10f, 0.98f);

        // Borda ciano/neon com Outline
        Outline winOutline = secretPanelGO.AddComponent<Outline>();
        winOutline.effectColor = new Color(0.18f, 0.82f, 0.92f, 0.85f);
        winOutline.effectDistance = new Vector2(2f, -2f);

        // 4. Header
        GameObject headerObj = new GameObject("Header");
        headerObj.transform.SetParent(secretPanelGO.transform, false);
        RectTransform hr = headerObj.AddComponent<RectTransform>();
        hr.anchorMin = new Vector2(0f, 1f);
        hr.anchorMax = new Vector2(1f, 1f);
        hr.pivot = new Vector2(0.5f, 1f);
        hr.anchoredPosition = new Vector2(0f, -10f);
        hr.sizeDelta = new Vector2(0f, 65f);

        // Título e Subtítulo no Header
        GameObject titleObj = new GameObject("Title");
        titleObj.transform.SetParent(headerObj.transform, false);
        RectTransform tr = titleObj.AddComponent<RectTransform>();
        tr.anchorMin = new Vector2(0f, 0.45f);
        tr.anchorMax = new Vector2(0.9f, 1f);
        tr.anchoredPosition = new Vector2(25f, 0f);
        tr.sizeDelta = Vector2.zero;

        TextMeshProUGUI titleTxt = titleObj.AddComponent<TextMeshProUGUI>();
        titleTxt.text = "🔒 <color=#00E5FF>PAINEL SECRETO DE COMANDOS</color> <color=#778899>// CHEAT SHEET DO DESENVOLVEDOR</color>";
        titleTxt.fontSize = 20f;
        titleTxt.fontStyle = FontStyles.Bold;
        titleTxt.color = Color.white;
        titleTxt.alignment = TextAlignmentOptions.Left;

        GameObject subObj = new GameObject("Subtitle");
        subObj.transform.SetParent(headerObj.transform, false);
        RectTransform sr = subObj.AddComponent<RectTransform>();
        sr.anchorMin = new Vector2(0f, 0f);
        sr.anchorMax = new Vector2(0.9f, 0.45f);
        sr.anchoredPosition = new Vector2(25f, 0f);
        sr.sizeDelta = Vector2.zero;

        TextMeshProUGUI subTxt = subObj.AddComponent<TextMeshProUGUI>();
        subTxt.text = "Atalho: Pressione <color=#FFE066>[Ctrl+Shift+F1]</color> ou <color=#FFE066>[ESC]</color> para fechar | Clique em <color=#00FF99>[EXECUTAR]</color> para testar qualquer cheat direto!";
        subTxt.fontSize = 12f;
        subTxt.color = new Color(0.7f, 0.8f, 0.9f);
        subTxt.alignment = TextAlignmentOptions.Left;

        // Botão Fechar [X]
        GameObject closeBtnObj = new GameObject("BtnClose");
        closeBtnObj.transform.SetParent(headerObj.transform, false);
        RectTransform cbr = closeBtnObj.AddComponent<RectTransform>();
        cbr.anchorMin = new Vector2(1f, 0.5f);
        cbr.anchorMax = new Vector2(1f, 0.5f);
        cbr.pivot = new Vector2(1f, 0.5f);
        cbr.sizeDelta = new Vector2(40f, 40f);
        cbr.anchoredPosition = new Vector2(-20f, 0f);

        Image closeImg = closeBtnObj.AddComponent<Image>();
        closeImg.color = new Color(0.6f, 0.15f, 0.15f, 0.9f);

        Button closeBtn = closeBtnObj.AddComponent<Button>();
        closeBtn.onClick.AddListener(CloseSecretCheatPanel);

        GameObject closeTxtObj = new GameObject("X");
        closeTxtObj.transform.SetParent(closeBtnObj.transform, false);
        RectTransform ctr = closeTxtObj.AddComponent<RectTransform>();
        ctr.anchorMin = Vector2.zero;
        ctr.anchorMax = Vector2.one;
        ctr.sizeDelta = Vector2.zero;

        TextMeshProUGUI closeTxt = closeTxtObj.AddComponent<TextMeshProUGUI>();
        closeTxt.text = "✕";
        closeTxt.fontSize = 20f;
        closeTxt.fontStyle = FontStyles.Bold;
        closeTxt.color = Color.white;
        closeTxt.alignment = TextAlignmentOptions.Center;

        // 5. Barra de Ações Rápidas (Acesso Direto com 1 clique, sem precisar rolar)
        GameObject quickBarObj = new GameObject("QuickActionBar");
        quickBarObj.transform.SetParent(secretPanelGO.transform, false);
        RectTransform qbr = quickBarObj.AddComponent<RectTransform>();
        qbr.anchorMin = new Vector2(0f, 1f);
        qbr.anchorMax = new Vector2(1f, 1f);
        qbr.pivot = new Vector2(0.5f, 1f);
        qbr.anchoredPosition = new Vector2(0f, -76f);
        qbr.sizeDelta = new Vector2(-40f, 38f);

        HorizontalLayoutGroup hlg = quickBarObj.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;
        hlg.childForceExpandHeight = true;

        CreateQuickActionButton(quickBarObj.transform, "⚔️ GLAIVE", "arma glaive", new Color(0.1f, 0.45f, 0.6f, 0.95f), new Color(0.2f, 0.85f, 1.0f));
        CreateQuickActionButton(quickBarObj.transform, "🔫 PISTOLA", "arma pistola", new Color(0.1f, 0.45f, 0.6f, 0.95f), new Color(0.2f, 0.85f, 1.0f));
        CreateQuickActionButton(quickBarObj.transform, "🪓 TALHADOR", "arma machado", new Color(0.1f, 0.45f, 0.6f, 0.95f), new Color(0.2f, 0.85f, 1.0f));
        CreateQuickActionButton(quickBarObj.transform, "🗡️ ADAGA", "arma adaga", new Color(0.1f, 0.45f, 0.6f, 0.95f), new Color(0.2f, 0.85f, 1.0f));
        CreateQuickActionButton(quickBarObj.transform, "🔓 LIBERAR ARMAS", "armas", new Color(0.55f, 0.35f, 0.05f, 0.95f), new Color(1.0f, 0.8f, 0.2f));
        CreateQuickActionButton(quickBarObj.transform, "💖 CURAR FULL", "heal", new Color(0.6f, 0.15f, 0.2f, 0.95f), new Color(1.0f, 0.4f, 0.5f));
        CreateQuickActionButton(quickBarObj.transform, "⚡ SUPER GUN", "supergun", new Color(0.5f, 0.1f, 0.6f, 0.95f), new Color(0.9f, 0.4f, 1.0f));

        // 6. Scroll View
        GameObject scrollObj = new GameObject("ScrollView");
        scrollObj.transform.SetParent(secretPanelGO.transform, false);
        RectTransform scr = scrollObj.AddComponent<RectTransform>();
        scr.anchorMin = new Vector2(0f, 0f);
        scr.anchorMax = new Vector2(1f, 1f);
        scr.offsetMin = new Vector2(20f, 15f);
        scr.offsetMax = new Vector2(-20f, -125f);

        ScrollRect scrollRect = scrollObj.AddComponent<ScrollRect>();
        secretScrollRect = scrollRect;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.scrollSensitivity = 50f;

        // Viewport (com Image invisível para capturar raycast de drag e scroll wheel)
        GameObject viewport = new GameObject("Viewport");
        viewport.transform.SetParent(scrollObj.transform, false);
        RectTransform vr = viewport.AddComponent<RectTransform>();
        vr.anchorMin = Vector2.zero;
        vr.anchorMax = Vector2.one;
        vr.sizeDelta = Vector2.zero;
        vr.pivot = new Vector2(0f, 1f);

        Image vpImg = viewport.AddComponent<Image>();
        vpImg.color = Color.clear;
        vpImg.raycastTarget = true;

        viewport.AddComponent<RectMask2D>();
        scrollRect.viewport = vr;

        // Content
        GameObject content = new GameObject("Content");
        content.transform.SetParent(viewport.transform, false);
        RectTransform cr = content.AddComponent<RectTransform>();
        cr.anchorMin = new Vector2(0f, 1f);
        cr.anchorMax = new Vector2(1f, 1f);
        cr.pivot = new Vector2(0.5f, 1f);
        cr.sizeDelta = new Vector2(0f, 0f);

        VerticalLayoutGroup vlg = content.AddComponent<VerticalLayoutGroup>();
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.spacing = 6f;
        vlg.padding = new RectOffset(6, 6, 6, 12);

        ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scrollRect.content = cr;

        // Scrollbar vertical (22px para ser fácil de clicar e arrastar)
        GameObject scrollbarObj = new GameObject("Scrollbar");
        scrollbarObj.transform.SetParent(scrollObj.transform, false);
        RectTransform sbr = scrollbarObj.AddComponent<RectTransform>();
        sbr.anchorMin = new Vector2(1f, 0f);
        sbr.anchorMax = new Vector2(1f, 1f);
        sbr.pivot = new Vector2(1f, 1f);
        sbr.sizeDelta = new Vector2(22f, 0f);
        sbr.anchoredPosition = Vector2.zero;

        Image sbarBg = scrollbarObj.AddComponent<Image>();
        sbarBg.color = new Color(0.1f, 0.14f, 0.2f, 0.6f);

        Scrollbar scrollbar = scrollbarObj.AddComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;

        // Sliding Area
        GameObject slideArea = new GameObject("SlidingArea");
        slideArea.transform.SetParent(scrollbarObj.transform, false);
        RectTransform sar = slideArea.AddComponent<RectTransform>();
        sar.anchorMin = Vector2.zero;
        sar.anchorMax = Vector2.one;
        sar.sizeDelta = Vector2.zero;

        // Handle
        GameObject handle = new GameObject("Handle");
        handle.transform.SetParent(slideArea.transform, false);
        RectTransform hrt = handle.AddComponent<RectTransform>();
        hrt.anchorMin = Vector2.zero;
        hrt.anchorMax = Vector2.one;
        hrt.sizeDelta = Vector2.zero;

        Image handleImg = handle.AddComponent<Image>();
        handleImg.color = new Color(0.2f, 0.7f, 0.9f, 0.85f);
        handleImg.raycastTarget = true;

        scrollbar.handleRect = hrt;
        scrollbar.targetGraphic = handleImg;
        scrollRect.verticalScrollbar = scrollbar;
        scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        scrollRect.verticalScrollbarSpacing = 4f;

        // Popula as categorias e comandos
        string lastCategory = "";
        foreach (var entry in SecretCheats)
        {
            if (entry.category != lastCategory)
            {
                lastCategory = entry.category;
                CreateCategoryHeader(content.transform, entry.category);
            }
            CreateCheatRow(content.transform, entry);
        }

        Canvas.ForceUpdateCanvases();
        scrollRect.verticalNormalizedPosition = 1f;
    }

    private void CreateQuickActionButton(Transform parent, string label, string payload, Color bgColor, Color outlineColor)
    {
        GameObject btnObj = new GameObject("QBtn_" + label);
        btnObj.transform.SetParent(parent, false);

        Image btnImg = btnObj.AddComponent<Image>();
        btnImg.color = bgColor;

        Outline ol = btnObj.AddComponent<Outline>();
        ol.effectColor = outlineColor;
        ol.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.AddComponent<Button>();
        btn.onClick.AddListener(() => ExecuteFromSecretPanel(payload));

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(btnObj.transform, false);
        RectTransform tr = txtObj.AddComponent<RectTransform>();
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.sizeDelta = Vector2.zero;

        TextMeshProUGUI txt = txtObj.AddComponent<TextMeshProUGUI>();
        txt.text = label;
        txt.fontSize = 11f;
        txt.fontStyle = FontStyles.Bold;
        txt.color = Color.white;
        txt.alignment = TextAlignmentOptions.Center;
    }

    private void CreateCategoryHeader(Transform parent, string categoryName)
    {
        GameObject catObj = new GameObject("Cat_" + categoryName);
        catObj.transform.SetParent(parent, false);

        LayoutElement le = catObj.AddComponent<LayoutElement>();
        le.preferredHeight = 32f;
        le.minHeight = 32f;

        Image catBg = catObj.AddComponent<Image>();
        catBg.color = new Color(0.12f, 0.18f, 0.28f, 0.85f);

        GameObject textObj = new GameObject("Text");
        textObj.transform.SetParent(catObj.transform, false);
        RectTransform tr = textObj.AddComponent<RectTransform>();
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(12f, 0f);
        tr.offsetMax = new Vector2(-12f, 0f);

        TextMeshProUGUI txt = textObj.AddComponent<TextMeshProUGUI>();
        txt.text = categoryName;
        txt.fontSize = 13f;
        txt.fontStyle = FontStyles.Bold;
        txt.color = new Color(1.0f, 0.88f, 0.45f);
        txt.alignment = TextAlignmentOptions.MidlineLeft;
    }

    private void CreateCheatRow(Transform parent, CheatEntry entry)
    {
        GameObject rowObj = new GameObject("Row_" + entry.command);
        rowObj.transform.SetParent(parent, false);

        LayoutElement le = rowObj.AddComponent<LayoutElement>();
        le.preferredHeight = 52f;
        le.minHeight = 52f;

        Image rowBg = rowObj.AddComponent<Image>();
        rowBg.color = new Color(0.07f, 0.09f, 0.14f, 0.9f);

        // Container do Texto (lado esquerdo)
        GameObject textContainer = new GameObject("TextContainer");
        textContainer.transform.SetParent(rowObj.transform, false);
        RectTransform tcr = textContainer.AddComponent<RectTransform>();
        tcr.anchorMin = new Vector2(0f, 0f);
        tcr.anchorMax = new Vector2(1f, 1f);
        tcr.offsetMin = new Vector2(14f, 4f);
        tcr.offsetMax = new Vector2(-130f, -4f);

        TextMeshProUGUI cmdTxt = textContainer.AddComponent<TextMeshProUGUI>();
        string aliasText = string.IsNullOrEmpty(entry.aliases) || entry.aliases == "-" 
            ? "" 
            : $" <color=#778899>({entry.aliases})</color>";
        cmdTxt.text = $"<b><color=#00F0FF>{entry.command}</color></b>{aliasText}\n<size=11><color=#CCDDEE>{entry.description}</color></size>";
        cmdTxt.fontSize = 13f;
        cmdTxt.alignment = TextAlignmentOptions.MidlineLeft;

        // Botão Executar (lado direito)
        GameObject btnObj = new GameObject("BtnExec_" + entry.command);
        btnObj.transform.SetParent(rowObj.transform, false);
        RectTransform br = btnObj.AddComponent<RectTransform>();
        br.anchorMin = new Vector2(1f, 0.5f);
        br.anchorMax = new Vector2(1f, 0.5f);
        br.pivot = new Vector2(1f, 0.5f);
        br.sizeDelta = new Vector2(110f, 34f);
        br.anchoredPosition = new Vector2(-10f, 0f);

        Image btnImg = btnObj.AddComponent<Image>();
        btnImg.color = new Color(0.12f, 0.48f, 0.32f, 0.95f);

        Outline btnOutline = btnObj.AddComponent<Outline>();
        btnOutline.effectColor = new Color(0.3f, 0.9f, 0.6f, 0.8f);
        btnOutline.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.AddComponent<Button>();
        string payload = entry.executePayload;
        btn.onClick.AddListener(() => ExecuteFromSecretPanel(payload));

        GameObject btnTxtObj = new GameObject("Text");
        btnTxtObj.transform.SetParent(btnObj.transform, false);
        RectTransform btr = btnTxtObj.AddComponent<RectTransform>();
        btr.anchorMin = Vector2.zero;
        btr.anchorMax = Vector2.one;
        btr.sizeDelta = Vector2.zero;

        TextMeshProUGUI bTxt = btnTxtObj.AddComponent<TextMeshProUGUI>();
        bTxt.text = "EXECUTAR";
        bTxt.fontSize = 12f;
        bTxt.fontStyle = FontStyles.Bold;
        bTxt.color = Color.white;
        bTxt.alignment = TextAlignmentOptions.Center;
    }

    // ─── PROCESSAMENTO DE COMANDOS DIGITADOS ─────────────────────────────────

    // Comandos que não dão vantagem nenhuma: não carimbam a run como modificada.
    private static bool IsHarmlessCommand(string command)
    {
        string c = command.ToLowerInvariant();
        return c.StartsWith("seed") || c == "epta" || c == "aim" || c == "mira";
    }

    public void CheckConsoleCommand(string typedText)
    {
        CheckConsoleCommand(typedText, closeConsoleAfter: true);
    }

    public void CheckConsoleCommand(string typedText, bool closeConsoleAfter)
    {
        // Se typedText foi passado diretamente (ex: pelo botão EXECUTAR), usa ele.
        // Se estiver vazio, pega da caixa de texto consoleInput.
        string textoReal = typedText;
        if (string.IsNullOrWhiteSpace(textoReal) && consoleInput != null)
        {
            textoReal = consoleInput.text;
        }

        if (string.IsNullOrWhiteSpace(textoReal)) 
        {
            Debug.LogWarning("🔍 CHEAT: A caixa de texto foi lida como completamente vazia.");
            if (closeConsoleAfter && isConsoleActive) ToggleConsole();
            return;
        }

        string command = textoReal.Replace("/", "").Trim();
        bool commandRecognized = true; // vira false no "não reconhecido", lá no fim
        Debug.Log($"🔍 CHEAT: O script limpou o texto recebido e tentará bater esta palavra com a senha: '{command}'");


        // Build final: só o comando seed funciona. Qualquer outro é recusado.
        if (!CheatsAllowed && !command.StartsWith("seed", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogWarning("💻 Console: na build final, só o comando seed funciona.");
            if (closeConsoleAfter && isConsoleActive) ToggleConsole();
            return;
        }

        // ── AJUDA / MANUAL SECRETO ──
        if (string.Equals(command, "help", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "ajuda", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "comandos", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "commands", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "lista", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "secret", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "segredo", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "cheats", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "cheatlist", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "?", System.StringComparison.OrdinalIgnoreCase))
        {
            if (isConsoleActive) ToggleConsole();
            OpenSecretCheatPanel();
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("🔒 Painel Secreto de Comandos Aberto! [F1]");
            }
            return;
        }
        else if (string.Equals(command, "desbloquear tudo do eptinho", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "desbloquear tudo eptinho", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "desbloquear eptinho", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "unlock eptinho", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "eptinho all", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "eptinho", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "tudo eptinho", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "unlock bestiario", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "unlock bestiário", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "unlockbestiario", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "unlockbestiário", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "bestiario", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "bestiário", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "itens", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "catalogo", System.StringComparison.OrdinalIgnoreCase))
        {
            DesbloquearTudoEptinho();
        }
        else if (string.Equals(command, "EPTA", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Comando EPTA Recebido! Iniciando Breakdance...");
            
            if (playerAnimator != null)
            {
                playerAnimator.SetTrigger("Breakdance");
                Debug.Log("💻 CHEAT: Gatilho 'Breakdance' enviado com sucesso para o Animator!");
            }
            else
            {
                Debug.LogError("🚨 CHEAT ERROR: O comando rodou, mas você não arrastou o Animator para o script CheatConsole!");
            }
        }
        else if (string.Equals(command, "killall", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Comando KILLALL Recebido! Eliminando todos os inimigos...");

            DummyHealth[] dummies = Object.FindObjectsByType<DummyHealth>(FindObjectsSortMode.None);
            int count = 0;
            foreach (DummyHealth dummy in dummies)
            {
                if (dummy != null)
                {
                    if (dummy.CompareTag("Player")) continue;
                    
                    dummy.isInvulnerable = false;
                    dummy.grantsBiomass = false; // killall não concede Biomassa
                    dummy.TakeDamage(999999);
                    count++;
                }
            }

            ShardSwarmHealth[] swarms = Object.FindObjectsByType<ShardSwarmHealth>(FindObjectsSortMode.None);
            foreach (ShardSwarmHealth swarm in swarms)
            {
                if (swarm != null)
                {
                    swarm.isInvulnerable = false;
                    swarm.SetHealth(0);
                    count++;
                }
            }

            string statusText = $"{count} inimigos eliminados com sucesso!";
            Debug.Log($"💻 CHEAT: {statusText}");
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso(statusText);
            }
        }
        else if (string.Equals(command, "endless", System.StringComparison.OrdinalIgnoreCase))
        {
            if (RunManager.instance != null)
            {
                RunManager.instance.SetEndlessMode(!RunManager.instance.isEndlessMode);
                Debug.Log($"💻 CHEAT: Modo Endless alterado para: {RunManager.instance.isEndlessMode}");

                if (EptinhoPopupController.instancia != null)
                {
                    string statusText = RunManager.instance.isEndlessMode ? "Modo Endless ATIVADO!" : "Modo Endless DESATIVADO!";
                    EptinhoPopupController.instancia.MostrarPopupAviso(statusText);
                }
            }
        }
        else if (command.StartsWith("setmutation", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("mutacao", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("mutation", System.StringComparison.OrdinalIgnoreCase))
        {
            if (RunManager.instance == null)
            {
                Debug.LogWarning("💻 CHEAT: RunManager não encontrado na cena.");
            }
            else
            {
                string[] parts = command.Split(' ');
                string arg = parts.Length > 1 ? parts[1].Trim().ToLower() : "";
                AbyssMutationType chosen = AbyssMutationType.None;
                bool valid = true;

                if (arg.Contains("gigant") || arg.Contains("giant")) chosen = AbyssMutationType.GigantismoAbissal;
                else if (arg.Contains("fissur") || arg.Contains("letal") || arg.Contains("lethal")) chosen = AbyssMutationType.FissuraLetal;
                else if (arg.Contains("espor") || arg.Contains("spore") || arg.Contains("explos")) chosen = AbyssMutationType.EsporosInstaveis;
                else if (arg.Contains("elite") || arg.Contains("horda")) chosen = AbyssMutationType.HordaDeElites;
                else if (arg.Contains("frenesi") || arg.Contains("frenzy")) chosen = AbyssMutationType.FrenesiAbissal;
                else if (arg.Contains("caos") || arg.Contains("chaos") || arg.Contains("sinfonia")) chosen = AbyssMutationType.SinfoniaDoCaos;
                else if (arg.Contains("fortun") || arg.Contains("drop")) chosen = AbyssMutationType.FortunaDoAbismo;
                else if (arg == "none" || arg == "off" || arg == "clear") chosen = AbyssMutationType.None;
                else valid = false;

                if (valid)
                {
                    RunManager.instance.ForceActiveMutation(chosen);
                    string msg = $"Mutação do Abismo ativa: {RunManager.instance.GetActiveMutationsShortNames()}";
                    Debug.Log($"💻 CHEAT: {msg}");
                    if (EptinhoPopupController.instancia != null)
                    {
                        EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                    }
                }
                else
                {
                    string usage = "Uso: setmutation <gigantismo | fissura | esporos | elites | frenesi | caos | fortuna | none>";
                    Debug.LogWarning($"💻 CHEAT: {usage}");
                    if (EptinhoPopupController.instancia != null)
                    {
                        EptinhoPopupController.instancia.MostrarPopupAviso(usage);
                    }
                }
            }
        }
        // ── SEED DA RUN ── "seed:TESTE1" define a seed da próxima run; "seed" sozinho mostra a seed ativa.
        else if (command.StartsWith("seed", System.StringComparison.OrdinalIgnoreCase))
        {
            // Pega tudo depois de "seed", sem os dois-pontos e sem espaços. Ex: "seed:TESTE1" vira "TESTE1".
            string seedText = command.Substring(4).TrimStart(':', ' ').Trim();
            string statusText;

            if (RunManager.instance == null)
            {
                statusText = "RunManager não encontrado. Use o comando na Base.";
            }
            else if (string.IsNullOrEmpty(seedText))
            {
                string active = RunManager.instance.ActiveSeedText;
                statusText = string.IsNullOrEmpty(active) ? "Nenhuma seed ativa ainda." : $"Seed ativa: {active}";
            }
            else
            {
                RunManager.instance.SetPendingSeed(seedText);
                statusText = $"Seed da próxima run: {seedText.ToUpperInvariant()}";
            }

            Debug.Log($"💻 CHEAT: {statusText}");
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso(statusText);
            }
        }
        else if (command.StartsWith("forca", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("str", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("strength", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("dano", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("damage", System.StringComparison.OrdinalIgnoreCase))
        {
            string[] parts = command.Split(' ');
            float val = 10f;
            if (parts.Length > 1 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsedVal))
            {
                val = parsedVal;
            }

            PlayerAttributesOffensive offStats = PlayerAttributesOffensive.Instance ?? Object.FindFirstObjectByType<PlayerAttributesOffensive>();
            if (offStats != null)
            {
                offStats.baseDamageMultiplier = val;
                string statusText = $"FORÇA BASE ALTERADA!\nbaseDamageMultiplier = {val}x";
                Debug.Log($"💻 CHEAT: {statusText}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(statusText);
                }
            }
            else
            {
                Debug.LogWarning("💻 CHEAT: PlayerAttributesOffensive não encontrado na cena!");
            }
        }
        else if (string.Equals(command, "heal", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "vida", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "curar", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "cura", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "god", System.StringComparison.OrdinalIgnoreCase))
        {
            PlayerHealth health = Object.FindFirstObjectByType<PlayerHealth>();
            if (health != null)
            {
                health.Heal(9999);
                string msg = "VIDA E ARMADURA RESTAURADAS AO MÁXIMO!";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                }
            }
            else
            {
                Debug.LogWarning("💻 CHEAT: PlayerHealth não encontrado na cena!");
            }
        }
        else if (string.Equals(command, "biomassa", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "biomass", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "bio", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "fullbio", System.StringComparison.OrdinalIgnoreCase))
        {
            SuitHealingSystem suit = SuitHealingSystem.Instance != null ? SuitHealingSystem.Instance : Object.FindFirstObjectByType<SuitHealingSystem>();
            if (suit != null)
            {
                suit.FillBiomass();
                string msg = "BIOMASSA DO TRAJE EM 100%! Pressione [Q] para curar.";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                }
            }
            else
            {
                Debug.LogWarning("💻 CHEAT: SuitHealingSystem não encontrado na cena!");
            }
        }
        else if (string.Equals(command, "allmobs", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "spawnall", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "mobs", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "mobsall", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "showcase", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "bichos", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "todosmobs", System.StringComparison.OrdinalIgnoreCase))
        {
            RoomController.forceAllMobsMode = true;
            int spawned = RoomController.SpawnAllMobsNow();

            string statusText = $"MODO TODOS OS MOBS ATIVADO!\n{spawned} bichos spawnados na sala!";
            Debug.Log($"💻 CHEAT: {statusText}");

            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso(statusText);
            }
        }
        else if (string.Equals(command, "togglemobs", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "normalmobs", System.StringComparison.OrdinalIgnoreCase))
        {
            RoomController.forceAllMobsMode = !RoomController.forceAllMobsMode;
            string statusText = RoomController.forceAllMobsMode ? "Modo Todos os Mobs: ATIVADO!" : "Modo Todos os Mobs: DESATIVADO (Normal)";
            Debug.Log($"💻 CHEAT: {statusText}");

            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso(statusText);
            }
        }
        else if (string.Equals(command, "rebirth", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "eliterebirth", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "rebirthelite", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "forcerebirth", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "renascer", System.StringComparison.OrdinalIgnoreCase))
        {
            DummyHealth.forceEliteRebirth = !DummyHealth.forceEliteRebirth;
            ShardSwarmHealth.forceEliteRebirth = DummyHealth.forceEliteRebirth;
            string status = DummyHealth.forceEliteRebirth ? "ATIVADO (100% de chance ao matar)" : "DESATIVADO (10% normal)";
            string statusText = $"RENASCIMENTO ELITE: {status}";
            Debug.Log($"💻 CHEAT: {statusText}");
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso(statusText);
            }
        }
        else if (string.Equals(command, "sinfonia", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "chaos", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "pactchaos", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "pactcaos", System.StringComparison.OrdinalIgnoreCase))
        {
            PlayerHealth ph = Object.FindFirstObjectByType<PlayerHealth>();
            if (ph != null)
            {
                ph.hasChaosSymphony = !ph.hasChaosSymphony;
                ph.hasDoubleLoot = ph.hasChaosSymphony;
                string status = ph.hasChaosSymphony ? "ATIVADA (+20% Drops, +Elites, Rebirth 35%)" : "DESATIVADA";
                string statusText = $"A SINFONIA DO CAOS: {status}";
                Debug.Log($"💻 CHEAT: {statusText}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(statusText);
                }
            }
        }
        else if (string.Equals(command, "recursos", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "allitems", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "giveall", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "cheats", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Recursos Infinitos! Adicionando +999 de todos os materiais...");
            if (DevCheatConsole.Instance != null)
            {
                DevCheatConsole.Instance.GiveAllResources(999);
            }
            else
            {
                if (SaveManager.instance != null && ItemDatabase.Instance != null)
                {
                    foreach (var item in ItemDatabase.Instance.allItems)
                    {
                        if (item != null && !string.IsNullOrEmpty(item.itemId))
                            SaveManager.instance.AddResourceToBase(item.itemId, 999);
                    }
                    SaveManager.instance.SavePersistentData();
                }
            }

            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("+999 Recursos Adicionados!");
            }
        }
        else if (string.Equals(command, "unlockall", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "equip", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Destravando todas as melhorias e sinergias!");
            UnlockAllWeapons();
            if (DevCheatConsole.Instance != null)
            {
                DevCheatConsole.Instance.UnlockAllEquipment();
            }
            if (SynergyCatalogManager.Instance != null)
            {
                SynergyCatalogManager.Instance.DiscoverAllSynergies();
            }
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("Todas as Melhorias, Armas e Sinergias Destravadas!");
            }
        }
        else if (string.Equals(command, "armas", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "weapons", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "allweapons", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "liberararmas", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "unlockweapons", System.StringComparison.OrdinalIgnoreCase))
        {
            UnlockAllWeapons();
        }
        else if (string.Equals(command, "supergun", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "superpistola", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "maxgun", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "godgun", System.StringComparison.OrdinalIgnoreCase))
        {
            ActivateSuperGunCheat();
        }
        else if (command.StartsWith("arma ", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("weapon ", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "pistola", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "machado", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "adaga", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "glaive", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "bumerangue", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "boomerang", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "exomorph", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "exo", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "exoburrow", System.StringComparison.OrdinalIgnoreCase))
        {
            string weaponArg = command;
            if (command.StartsWith("arma ", System.StringComparison.OrdinalIgnoreCase)) weaponArg = command.Substring(5).Trim();
            else if (command.StartsWith("weapon ", System.StringComparison.OrdinalIgnoreCase)) weaponArg = command.Substring(7).Trim();
            EquipWeaponCheat(weaponArg);
        }
        else if (string.Equals(command, "sinergias", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "synergies", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "synergy", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "unlocksynergies", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "mapasinergias", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "mapa", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Destravando todas as 10 sinergias para o mapa!");
            if (SynergyCatalogManager.Instance != null)
            {
                SynergyCatalogManager.Instance.DiscoverAllSynergies();
            }
            if (SynergyMapPrototype.Instance != null && SynergyMapPrototype.Instance.IsOpen)
            {
                SynergyMapPrototype.Instance.RefreshConstellation();
            }
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("✨ Todas as 10 Sinergias Alquímicas Catalogadas!\nPressione [M] para abrir o Mapa Cósmico.");
            }
        }
        else if (string.Equals(command, "unlocklore", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "lore", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "escrituras", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "scriptures", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "caderno", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "livro", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "journal", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "book", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Destravando todas as 18 escrituras e o Caderno do Pesquisador!");
            LoreManager.Instance.UnlockAllScripturesAndBook();
            JournalBookUI.Instance?.OpenJournal();
        }
        else if (string.Equals(command, "orbs", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "money", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: +99.999 Orbs!");
            if (DevCheatConsole.Instance != null)
            {
                DevCheatConsole.Instance.GiveMaxOrbs(99999);
            }
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("+99.999 Orbs Adicionados!");
            }
        }
        else if (string.Equals(command, "bosssolo", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "soloboss", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "bosstest", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "solo", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Carregando Sala do Boss em MODO SOLO (Sem Mobs)!");
            CloseSecretCheatPanel();
            BossPhase1_MobSpawner.SetBossSoloMode(true);

            if (RunManager.instance != null)
            {
                RunManager.instance.currentLevel = RunManager.instance.totalLevels;
                RunManager.instance.forceBossNextRun = true;
            }

            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("MODO SOLO DO BOSS ATIVADO!\nEntrando sem inimigos extras...");
            }

            if (Application.CanStreamedLevelBeLoaded("BossRoom_Cromatico"))
            {
                GameManager.EnsureInstance().LoadSceneWithLoading("BossRoom_Cromatico", false);
            }
            else if (Application.CanStreamedLevelBeLoaded("Geobionte"))
            {
                GameManager.EnsureInstance().LoadSceneWithLoading("Geobionte", false);
            }
        }
        else if (string.Equals(command, "boss", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "loadboss", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "gotoboss", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Forçando Boss Round e Carregando Sala do Boss Padrão!");
            CloseSecretCheatPanel();
            BossPhase1_MobSpawner.SetBossSoloMode(false);

            if (RunManager.instance != null)
            {
                RunManager.instance.currentLevel = RunManager.instance.totalLevels;
                RunManager.instance.forceBossNextRun = true;
                Debug.Log($"💻 CHEAT: currentLevel setado para {RunManager.instance.currentLevel}/{RunManager.instance.totalLevels}.");
            }

            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("Boss Round ATIVADO!\nEntrando no combate...");
            }

            if (Application.CanStreamedLevelBeLoaded("BossRoom_Cromatico"))
            {
                GameManager.EnsureInstance().LoadSceneWithLoading("BossRoom_Cromatico", false);
            }
            else if (Application.CanStreamedLevelBeLoaded("Geobionte"))
            {
                GameManager.EnsureInstance().LoadSceneWithLoading("Geobionte", false);
            }
        }
        else if (string.Equals(command, "poison", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "veneno", System.StringComparison.OrdinalIgnoreCase))
        {
            Tier4EffectManager t4 = Object.FindFirstObjectByType<Tier4EffectManager>();
            if (t4 != null)
            {
                t4.ActivateEffect(Tier4EffectType.Poison);
                string msg = "EFEITO T4 POISON ATIVADO!\nAtaques aplicam veneno com números verdes!";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                }
            }
            else
            {
                Debug.LogWarning("💻 CHEAT: Tier4EffectManager não encontrado na cena!");
            }
        }
        else if (string.Equals(command, "thorns", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "espinhos", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "espinho", System.StringComparison.OrdinalIgnoreCase))
        {
            PlayerAttributesDefensive def = Object.FindFirstObjectByType<PlayerAttributesDefensive>();
            if (def != null)
            {
                def.thorns += 20;
                string msg = $"THORNS AUMENTADO!\nRefletindo {def.thorns} de dano a atacantes!";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                }
            }
        }
        else if (string.Equals(command, "pact", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "mercador", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "pacto", System.StringComparison.OrdinalIgnoreCase))
        {
            PlayerHealth ph = Object.FindFirstObjectByType<PlayerHealth>();
            if (ph != null)
            {
                ph.SetPactCorrupted(!ph.hasPactCorrupted);
                string msg = ph.hasPactCorrupted ? "PACTO DO MERCADOR ATIVADO!\nAnimação de garras e sangue corrompido!" : "PACTO DO MERCADOR REMOVIDO!";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                }
            }
        }
        else if (string.Equals(command, "aim", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "mira", System.StringComparison.OrdinalIgnoreCase))
        {
            AimSettings.ToggleMode();
            string msg = $"MODO DE MIRA ALTERADO: {(AimSettings.IsMouseAim ? "MOUSE (PADRÃO)" : "DIREÇÃO DO PERSONAGEM (WASD)")}";
            Debug.Log($"💻 CHEAT: {msg}");
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso(msg);
            }
        }
        else if (string.Equals(command, "resetcaderno", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "resetlivro", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "resetbook", System.StringComparison.OrdinalIgnoreCase))
        {
            if (SaveManager.instance != null && SaveManager.instance.CachedData != null)
            {
                SaveManager.instance.CachedData.hasFoundResearcherBook = false;
                SaveManager.instance.SavePersistentData();
            }
            if (FloatingBookDisplay.Instance != null)
            {
                FloatingBookDisplay.Instance.CheckBookVisibility();
            }
            string msg = "CADERNO RESETADO!\nAgora você pode encontrá-lo no chão da Safe Room novamente.";
            Debug.Log($"💻 CHEAT: {msg}");
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso(msg);
            }
        }
        else if (string.Equals(command, "limparescrituras", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "clearscriptures", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "clearlore", System.StringComparison.OrdinalIgnoreCase))
        {
            if (LoreManager.Instance != null)
            {
                LoreManager.Instance.LimparEscriturasSalvas();
                string msg = "ESCRITURAS E BLUEPRINTS RESETADOS!\nTodas as páginas voltaram a ficar em branco.";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                }
            }
        }
        else if (string.Equals(command, "door", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "porta", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "lab", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "opendoor", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "abrirporta", System.StringComparison.OrdinalIgnoreCase))
        {
            if (SaveManager.instance != null)
            {
                SaveManager.instance.AddCraftedEquipment("eq_consertar_porta");
                SaveManager.instance.SavePersistentData();
            }
            LabDoorManager doorManager = Object.FindFirstObjectByType<LabDoorManager>();
            if (doorManager != null)
            {
                doorManager.UpdateDoorState();
            }
            string msg = "PORTA DO LABORATÓRIO CONSERTADA E ABERTA!";
            Debug.Log($"💻 CHEAT: {msg}");
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso(msg);
            }
        }
        else if (string.Equals(command, "clearinv", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "limparinv", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "limparmochila", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "emptyinv", System.StringComparison.OrdinalIgnoreCase))
        {
            PlayerInventory inv = Object.FindFirstObjectByType<PlayerInventory>();
            if (inv != null)
            {
                inv.ClearInventory();
                string msg = "MOCHILA ESVAZIADA (0/10 SLOTS)!\nPronta para novos testes de fusão!";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null)
                {
                    EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                }
            }
        }
        else if (command.StartsWith("t4", System.StringComparison.OrdinalIgnoreCase))
        {
            string[] parts = command.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            string sub = parts.Length > 1 ? parts[1].ToLower() : "";
            PlayerInventory inv = Object.FindFirstObjectByType<PlayerInventory>();
            PlayerEssence ess = Object.FindFirstObjectByType<PlayerEssence>();
            if (ess != null) ess.AddEssence(5000);

            if (sub == "dash" || sub == "explosive" || sub == "sharp")
            {
                if (inv != null) inv.AddItem("04sb", 1);
                string msg = "T4 DASH (04sb) CONCEDIDO!\n+5000 Essência. Abra a câmara e infunda para Dash Explosivo (+50% alcance + AoE)!";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null) EptinhoPopupController.instancia.MostrarPopupAviso(msg);
            }
            else if (sub == "aimbot" || sub == "gun" || sub == "watcher" || sub == "mira")
            {
                if (inv != null) inv.AddItem("watcher_beacon_t4", 1);
                string msg = "T4 PISTOLA AIMBOT (watcher_beacon_t4) CONCEDIDO!\n+5000 Essência. Abra a câmara e infunda para Disparos Teleguiados!";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null) EptinhoPopupController.instancia.MostrarPopupAviso(msg);
            }
            else
            {
                if (inv != null)
                {
                    inv.AddItem("04sb", 1);
                    inv.AddItem("watcher_beacon_t4", 1);
                }
                string msg = "ITENS T4 CONCEDIDOS (04sb Dash + watcher_beacon_t4 Aimbot)!\n+5000 Essência para testar!";
                Debug.Log($"💻 CHEAT: {msg}");
                if (EptinhoPopupController.instancia != null) EptinhoPopupController.instancia.MostrarPopupAviso(msg);
            }
        }
        else if (command.StartsWith("fusao", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("combo", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("synergy", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("sinergia", System.StringComparison.OrdinalIgnoreCase))
        {
            string[] parts = command.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            int comboNum = 1;
            if (parts.Length > 1) int.TryParse(parts[1], out comboNum);
            GiveSynergyComboItems(comboNum);
        }
        else if (command.StartsWith("giveitem", System.StringComparison.OrdinalIgnoreCase) ||
                 command.StartsWith("item", System.StringComparison.OrdinalIgnoreCase))
        {
            string[] parts = command.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 1)
            {
                string itemId = parts[1].Trim();
                PlayerInventory inv = Object.FindFirstObjectByType<PlayerInventory>();
                if (inv != null)
                {
                    bool ok = inv.AddItem(itemId, 1);
                    string msg = ok ? $"ITEM CONCEDIDO: {itemId}!" : $"FALHA: Mochila cheia (10/10)!";
                    Debug.Log($"💻 CHEAT: {msg}");
                    if (EptinhoPopupController.instancia != null) EptinhoPopupController.instancia.MostrarPopupAviso(msg);
                }
            }
        }
        else if (string.Equals(command, "reset", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "novojogo", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "newgame", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "resetall", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(command, "resetsave", System.StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("💻 CHEAT APROVADO: Reiniciando jogo e zerando save!");
            CloseSecretCheatPanel();
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso("REINICIANDO JORNADA DO ZERO...");
            }
            SaveManager.RestartGameFromZero();
        }
        else
        {
            Debug.LogWarning($"💻 Console: Comando '{command}' não reconhecido.");
            commandRecognized = false;
        }


        // ── INTEGRIDADE: cheat reconhecido (que não seja inofensivo) carimba a run como modificada ──
        if (commandRecognized && !IsHarmlessCommand(command))
        {
            RunStatsManager.Instance?.MarkRunModified($"cheat: {command}");
        }

        // Depois de tentar o cheat, fecha o console pro jogo voltar ao normal (se solicitado e estiver ativo)
        if (closeConsoleAfter && isConsoleActive)
        {
            ToggleConsole(); 
        }
    }

    public static void GiveSynergyComboItems(int comboNum)
    {
        PlayerInventory inv = Object.FindFirstObjectByType<PlayerInventory>();
        if (inv == null)
        {
            Debug.LogWarning("💻 CHEAT: PlayerInventory não encontrado!");
            return;
        }

        // Limpa a mochila primeiro para que os itens caibam sem conflito
        inv.ClearInventory();

        string comboName = "";
        string[] itemsToGive = null;

        switch (comboNum)
        {
            case 1:
                comboName = "Chuva de Lâminas (Goblin + SharpBlur)";
                itemsToGive = new[] { "goblin_coin_t1", "01sb" };
                break;
            case 2:
                comboName = "Parede Intransponível (+30 Armadura / Golem + Sentinela)";
                itemsToGive = new[] { "golem_chip_t1", "bismutado_placa_t2" };
                break;
            case 3:
                comboName = "Corte Congelante (Cristalus + SharpBlur)";
                itemsToGive = new[] { "02cl", "03sb" };
                break;
            case 4:
                comboName = "Assassino Fantasma (Aranha + Pedra Mágica)";
                itemsToGive = new[] { "spider_silk_t2", "magic_rune_t2" };
                break;
            case 5:
                comboName = "Domínio de Espaço (Totem + Watcher)";
                itemsToGive = new[] { "totem_carved_t2", "02cw" };
                break;
            case 6:
                comboName = "Tempestade Focada (Tuner + Shard Swarm)";
                itemsToGive = new[] { "tuner_lens_t2", "shard_resonant_t2" };
                break;
            case 7:
                comboName = "Aura Espinhosa (Peixe + Cristalus)";
                itemsToGive = new[] { "peixe_escama_t1", "01cl" };
                break;
            case 8:
                comboName = "Fuga Explosiva (Totem + Goblin)";
                itemsToGive = new[] { "totem_stone_t1", "goblin_braço_t2" };
                break;
            case 9:
                comboName = "Berserker Imortal (4 Itens: Golem T4 + Bismutado + Istar + Aranha)";
                itemsToGive = new[] { "golem_heart_t4", "bismutado_glândula_t3", "shard_splinter_t1", "spider_leg_t1" };
                break;
            case 10:
                comboName = "Veneno Corrosivo (Peixe + Aranha)";
                itemsToGive = new[] { "Peixe_barbatana_t3", "spider_fang_t3" };
                break;
            case 11:
                comboName = "Baluarte de Obsidiana (+40 Armadura / Golem T2 + Pedra Mágica)";
                itemsToGive = new[] { "golem_plate_t2", "magic_dust_t1" };
                break;
            case 12:
                comboName = "Impacto Sísmico (Golem + Totem)";
                itemsToGive = new[] { "golem_core_t3", "totem_ancient_t3" };
                break;
            case 13:
                comboName = "Mira Focada do Vigia (Watcher + SharpBlur)";
                itemsToGive = new[] { "watcher_lens_t1", "02sb" };
                break;
            case 14:
                comboName = "Eco Hipnótico (Tuner + Cristalus)";
                itemsToGive = new[] { "tuner_shard_t1", "03cl" };
                break;
            case 15:
                comboName = "Toxina Ardente (Peixe + Goblin)";
                itemsToGive = new[] { "Peixe_guelra_t2", "goblin_amulet_t3" };
                break;
            case 16:
                comboName = "Cintilação Espectral (Pedra Mágica + Aranha)";
                itemsToGive = new[] { "magic_essence_t3", "spider_silk_t2" };
                break;
            case 17:
                comboName = "Frenesi de Estilhaços (Shard Swarm + SharpBlur)";
                itemsToGive = new[] { "shard_refract_t3", "01sb" };
                break;
            case 18:
                comboName = "Fortaleza de Titânio (+30 Armadura / Sentinela + Totem)";
                itemsToGive = new[] { "bismutado_placa_t2", "totem_carved_t2" };
                break;
            case 19:
                comboName = "Cataclismo Arcano (Bismutado + Tuner)";
                itemsToGive = new[] { "bismutado_t2", "tuner_prism_t3" };
                break;
            case 20:
                comboName = "Supercondutividade Alquímica (Cristalus + Goblin)";
                itemsToGive = new[] { "03cl", "goblin_bomb_t4" };
                break;
            case 21:
            default:
                comboName = "A Ascensão: Modo Deus (+100 Armadura / 4x Lendários T4)";
                itemsToGive = new[] { "golem_heart_t4", "goblin_bomb_t4", "watcher_beacon_t4", "sentinel_leg_t4" };
                break;
        }

        foreach (var item in itemsToGive)
        {
            inv.AddItem(item, 1);
        }

        string popup = $"FUSÃO #{comboNum} PRONTA!\n{comboName}\nPressione [ I ] para fundir!";
        Debug.Log($"💻 CHEAT: {popup}");
        if (EptinhoPopupController.instancia != null)
        {
            EptinhoPopupController.instancia.MostrarPopupAviso(popup);
        }
    }

    /// <summary>
    /// Desbloqueia permanentemente todas as armas (incluindo Ressonadora e Glaive) no save, blueprints e expositor WeaponRack.
    /// </summary>
    public void UnlockAllWeapons()
    {
        if (SaveManager.instance != null)
        {
            SaveManager.instance.AddCraftedEquipment("eq_crystal_axe");
            SaveManager.instance.AddCraftedEquipment("eq_arma_projetil");
            SaveManager.instance.AddCraftedEquipment("eq_arma_boomerang");

            if (SaveManager.instance.CachedData != null)
            {
                if (SaveManager.instance.CachedData.unlockedRobotBlueprints == null)
                    SaveManager.instance.CachedData.unlockedRobotBlueprints = new List<string>();
                if (!SaveManager.instance.CachedData.unlockedRobotBlueprints.Contains("eq_arma_projetil"))
                    SaveManager.instance.CachedData.unlockedRobotBlueprints.Add("eq_arma_projetil");
                if (!SaveManager.instance.CachedData.unlockedRobotBlueprints.Contains("eq_arma_boomerang"))
                    SaveManager.instance.CachedData.unlockedRobotBlueprints.Add("eq_arma_boomerang");
            }

            SaveManager.instance.SavePersistentData();
        }

        if (WeaponRack.Instance != null)
        {
            WeaponRack.Instance.UnlockAllSlots();
        }

        Debug.Log("💻 CHEAT APROVADO: Todas as armas desbloqueadas permanentemente no Expositor!");
        if (EptinhoPopupController.instancia != null)
        {
            EptinhoPopupController.instancia.MostrarPopupAviso("⚔️ TODAS AS ARMAS DESBLOQUEADAS!\n(Adaga de Quartzo, Talhador, Ressonadora e Glaive)");
        }
    }

    /// <summary>
    /// Desbloqueia e equipa uma arma diretamente na mão do jogador (útil em qualquer cena de teste).
    /// </summary>
    public void EquipWeaponCheat(string weaponName)
    {
        Player_WeaponManager wm = weaponManagerScript ?? GetComponent<Player_WeaponManager>() ?? GetComponentInChildren<Player_WeaponManager>() ?? Object.FindFirstObjectByType<Player_WeaponManager>();
        if (wm == null)
        {
            Debug.LogWarning("🔍 CHEAT: Player_WeaponManager não encontrado.");
            return;
        }

        string lower = (weaponName ?? "").ToLower().Trim();
        GameObject prefabToEquip = null;
        string displayName = "";

        if (lower.Contains("adaga") || lower.Contains("dagger") || lower.Contains("faca") || lower.Contains("quartzo"))
        {
            prefabToEquip = Resources.Load<GameObject>("dagger_low");
            displayName = "Adaga de Quartzo";
        }
        else if (lower.Contains("machado") || lower.Contains("axe") || lower.Contains("crystal_axe") || lower.Contains("talhador"))
        {
            prefabToEquip = Resources.Load<GameObject>("Crystal_Axe");
            displayName = "Talhador";
        }
        else if (lower.Contains("pistola") || lower.Contains("gun") || lower.Contains("tiro") || lower.Contains("ressonadora"))
        {
            prefabToEquip = Resources.Load<GameObject>("gunfake");
            displayName = "Ressonadora";
        }
        else if (lower.Contains("glaive") || lower.Contains("boomerang") || lower.Contains("bumerangue") || lower.Contains("bumerang"))
        {
            prefabToEquip = Resources.Load<GameObject>("Boomerang");
            displayName = "Glaive";
        }
        else if (lower.Contains("exo"))
        {
            prefabToEquip = Resources.Load<GameObject>("ExoMorph");
            displayName = "EXO-MORPH";
        }

        if (prefabToEquip != null)
        {
            UnlockAllWeapons();
            wm.EquipWeaponPrefab(prefabToEquip);
            if (EptinhoPopupController.instancia != null)
            {
                EptinhoPopupController.instancia.MostrarPopupAviso($"⚔️ ARMA EQUIPADA: {displayName}!");
            }
            Debug.Log($"💻 CHEAT: {displayName} equipada com sucesso no jogador!");
        }
        else
        {
            Debug.LogWarning($"🔍 CHEAT: Arma '{weaponName}' não reconhecida. Use: adaga, talhador, ressonadora, glaive ou exomorph.");
        }
    }

    /// <summary>
    /// Equipa a pistola e eleva seus parâmetros ao nível máximo (Modo Demonstração):
    /// 100% Multishot (6 projéteis extras em leque), Piercing 5, Ricochete 100% (3x), 
    /// Alcance 50m, Dano 75, Cadência ultra-rápida (0.15s), 24 cargas de bateria e Tiros Teleguiados (Homing)!
    /// </summary>
    public void ActivateSuperGunCheat()
    {
        // 1. Equipa a arma pistola imediatamente
        EquipWeaponCheat("pistola");

        // 2. Modifica os atributos ofensivos do jogador
        PlayerAttributesOffensive attr = PlayerAttributesOffensive.Instance 
            ?? GetComponentInChildren<PlayerAttributesOffensive>() 
            ?? Object.FindFirstObjectByType<PlayerAttributesOffensive>();

        if (attr != null)
        {
            attr.multiShotChance = 100f;
            attr.spread = 12f;
            attr.piercing = 5;
            attr.bounceChance = 100f;
            attr.bounceCount = 3;
            attr.weaponRangeProjectile = 50f;
            attr.critChance = 50f;
            attr.critMultiplier = 2.0f;
        }

        // 3. Modifica a arma GunAttack instanciada
        GunAttack gun = GetComponentInChildren<GunAttack>() 
            ?? Object.FindFirstObjectByType<GunAttack>();

        if (gun != null)
        {
            gun.baseDamage = 75;
            gun.maxExtraProjectiles = 6;
            gun.minimumProjectileRange = 50f;
            gun.fireCooldown = 0.15f;
            gun.batteryCapacity = 24;
            gun.passiveChargeRegenDelay = 0.4f;
            gun.passiveChargeRegenInterval = 0.15f;
            gun.batteryRechargeDuration = 0.5f;
            gun.RechargeBattery(24);
        }

        // 4. Ativa o efeito Tier 4 Homing (Pistola Teleguiada)
        Tier4EffectManager t4 = Object.FindFirstObjectByType<Tier4EffectManager>();
        if (t4 != null && !t4.HasEffect(Tier4EffectType.HomingProjectiles))
        {
            t4.ActivateEffect(Tier4EffectType.HomingProjectiles);
        }

        string msg = "🔥 SUPER PISTOLA ATIVADA!\nMultishot (6 tiros) + Piercing (5) + Ricochete (3x) + Homing + Cadência 0.15s!";
        Debug.Log($"💻 CHEAT: {msg}");
        if (EptinhoPopupController.instancia != null)
        {
            EptinhoPopupController.instancia.MostrarPopupAviso(msg);
        }
    }

    /// <summary>
    /// Desbloqueia simultaneamente todo o Bestiário de Monstros (filtrando inimigos inválidos)
    /// e todo o Catálogo de Itens/Minérios (com atributos 100% revelados), persistindo no Save.
    /// </summary>
    public void DesbloquearTudoEptinho()
    {
        Debug.Log("⭐ CHEAT APROVADO: Desbloquear Tudo do Eptinho acionado!");

        // 1. Desbloqueia todos os monstros válidos no Bestiário
        if (BestiarioManager.instancia != null)
        {
            BestiarioManager.instancia.DesbloquearTodosInimigos();
        }

        // 2. Desbloqueia todos os itens e minérios no Catálogo com atributos decodificados
        if (CatalogoManager.instancia != null)
        {
            CatalogoManager.instancia.DesbloquearTodosItens();
        }

        // 3. Desbloqueia todos os diálogos de história e transmissões da Lore
        EptinhoStoryDialogs.DesbloquearTodosDialogos();

        // 4. Decodifica 100% dos 20 encontros e revelações com o Mercador
        if (SaveManager.instance != null && SaveManager.instance.CachedData != null)
        {
            SaveManager.instance.CachedData.merchantEncounterCount = 20;
            SaveManager.instance.SavePersistentData();
        }

        // 5. Se o menu do Eptinho estiver aberto, atualiza todas as abas imediatamente
        if (EptinhoMenuController.Instance != null && EptinhoMenuController.Instance.gameObject.activeInHierarchy)
        {
            EptinhoMenuController.Instance.AtualizarAbaBestiario();
            EptinhoMenuController.Instance.AtualizarAbaCatalogo();
            EptinhoMenuController.Instance.AtualizarAbaLore();
            EptinhoMenuController.Instance.AtualizarAbaMercador();
        }

        // 4. Popup visual de confirmação na tela
        if (EptinhoPopupController.instancia != null)
        {
            EptinhoPopupController.instancia.MostrarPopupAviso(
                "⭐ EPTINHO 100% DESBLOQUEADO!\nBestiário de Criaturas e Catálogo de Itens Liberados!"
            );
        }
    }

    }
