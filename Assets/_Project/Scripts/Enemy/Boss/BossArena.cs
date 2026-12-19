using System.Collections;
using UnityEngine;
using UnityEngine.AI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.SceneManagement;
#endif

// Cena isolada de treino. O chefe só existe depois que a arma está equipada.
[DefaultExecutionOrder(-500)]
public sealed class BossArena : MonoBehaviour
{
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private GameObject playerHudPrefab;
    [SerializeField] private BossController bossPrefab;
    [SerializeField] private MoveCam followCamera;
    [SerializeField] private Collider floor;

    private static readonly string[] Weapons = { "Boomerang", "dagger_low", "Crystal_Axe", "gunfake", "ExoMorph" };
    private static readonly string[] Labels = { "Glaive", "Adaga de Quartzo", "Talhador", "Ressonadora", "EXO-MORPH" };
    private static readonly string[] Types = { "Bumerangue", "Adaga", "Machado", "Pistola", "Mutação" };

    private Player_WeaponManager equipment;
    private PlayerHealth health;
    private BossController boss;
    private NavMeshData navigation;
    private NavMeshDataInstance mesh;
    private int selection = -1;
    private string message;
    private bool finished;
    private bool won;

    private void Awake()
    {
        // O projeto permite entrar em Play Mode sem recarregar a cena ou o domínio.
        selection = -1;
        finished = won = false;
        message = null;
        Time.timeScale = 1f;
        // Apenas o piso entra na navegação. O bake não inclui os atores nem os efeitos temporários.
        Bounds bounds = floor.bounds;
        var source = new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.Translate(bounds.center + Vector3.down * 0.1f),
            size = new Vector3(bounds.size.x - 1f, 0.2f, bounds.size.z - 1f)
        };
        navigation = NavMeshBuilder.BuildNavMeshData(
            NavMesh.GetSettingsByID(bossPrefab.GetComponent<NavMeshAgent>().agentTypeID),
            new System.Collections.Generic.List<NavMeshBuildSource> { source },
            new Bounds(bounds.center, bounds.size + Vector3.up * 6f), Vector3.zero, Quaternion.identity);
        if (navigation == null)
        {
            message = "Falha ao criar a navegação da arena.";
            Debug.LogError(message, this);
            return;
        }
        mesh = NavMesh.AddNavMeshData(navigation);
        DrawRangeMarks();

        var hud = Instantiate(playerHudPrefab);
        hud.name = playerHudPrefab.name;
        var fade = hud.GetComponentInChildren<ScreenFader>(true);
        if (fade != null && fade.fadeImage != null) fade.fadeImage.enabled = false;
        var player = Instantiate(playerPrefab, new Vector3(0, 0, -5), Quaternion.identity);
        player.name = "Player";
        equipment = player.GetComponent<Player_WeaponManager>();
        health = player.GetComponent<PlayerHealth>();
        player.GetComponent<PlayerM>().enabled = false;
        player.GetComponent<DashM>().enabled = false;
        var stats = player.GetComponentInChildren<PlayerAttributesOffensive>(true);
        if (stats != null) stats.simularBuildBossPlaytest = false;

        followCamera.playerTransform = player.transform;
        followCamera.transform.position = player.transform.position + followCamera.offset;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Start()
    {
        RunStatsManager.Instance?.MarkRunModified("Arena de treino do boss");
    }

    private void OnDestroy()
    {
        if (finished) Time.timeScale = 1f;
        if (mesh.valid) mesh.Remove();
        if (navigation != null) Destroy(navigation);
    }

    private void DrawRangeMarks()
    {
        var material = ToxicSmokeZone.GetSharedSpritesDefaultMaterial();
        if (material == null) return;
        for (int radius = 5; radius <= 20; radius += 5)
        {
            var ring = new GameObject($"Raio {radius} m").AddComponent<LineRenderer>();
            ring.transform.SetParent(transform, false);
            ring.transform.rotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            ring.alignment = LineAlignment.TransformZ;
            ring.sharedMaterial = material;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ring.startColor = ring.endColor = new Color(0.44f, 0.65f, 0.78f, 0.23f);
            ring.startWidth = ring.endWidth = 0.045f;
            ring.loop = true;
            ring.positionCount = 128;
            for (int i = 0; i < ring.positionCount; ++i)
            {
                float angle = i * 2f * Mathf.PI / ring.positionCount;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0.015f, Mathf.Sin(angle) * radius));
            }
        }
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.F10))
        {
            RestartPractice();
            return;
        }
#endif
        if (selection < 0)
        {
            for (int i = 0; i < Weapons.Length; ++i)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i)) ||
                    Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + i)))
                    Choose(i);
            return;
        }
        if (!finished && boss != null && (boss.IsDead || health.isDead))
        {
            finished = true;
            won = boss.IsDead;
            // Mantém o resultado disponível sem abrir o fluxo de morte da campanha.
            Time.timeScale = 0f;
        }
    }

    private void Choose(int index)
    {
        if (selection >= 0 || equipment == null) return;
        var prefab = Resources.Load<GameObject>(Weapons[index]);
        if (prefab == null)
        {
            message = "Arma indisponível. Escolha outra.";
            return;
        }
        selection = index;
        StartCoroutine(BeginDuel(prefab));
    }

    private IEnumerator BeginDuel(GameObject weapon)
    {
        // Não transformar o clique do menu em um ataque carregado.
        yield return null;
        while (Input.GetMouseButton(0) || Input.GetMouseButton(1)) yield return null;
        equipment.GetComponent<PlayerM>().enabled = true;
        equipment.GetComponent<DashM>().enabled = true;
        equipment.EquipWeaponPrefab(weapon);
        boss = Instantiate(bossPrefab, new Vector3(0, 0, 5), Quaternion.Euler(0, 180, 0));
        boss.playerTransform = equipment.transform;
        // O prefab contém dois agentes na raiz. Só o primeiro é controlado pelo BossController.
        var agents = boss.GetComponents<NavMeshAgent>();
        for (int i = 1; i < agents.Length; ++i) agents[i].enabled = false;
        var spawner = boss.GetComponent<BossPhase1_MobSpawner>();
        if (spawner != null)
        {
            spawner.enableMobSpawning = false;
            spawner.enabled = false;
        }
        // Start inicializa vida, eventos e fase. StartFight é idempotente se a detecção já começou a luta.
        yield return null;
        if (boss != null && !boss.IsDead) boss.StartFight();
    }

    private static void Fill(Rect area, Color color)
    {
        Color old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = old;
    }

    private static GUIStyle TextStyle(int size, Color color)
    {
        var style = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold };
        style.normal.textColor = color;
        return style;
    }

    private void OnGUI()
    {
        if (selection >= 0 && !finished) return;
        var old = GUI.matrix;
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        if (scale <= 0) return;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280 * scale) / 2, (Screen.height - 720 * scale) / 2),
            Quaternion.identity, Vector3.one * scale);
        Color aqua = new Color(0.34f, 0.94f, 0.88f);
        Color panel = new Color(0.025f, 0.054f, 0.105f, 0.96f);
        var caption = TextStyle(15, aqua);
        var title = TextStyle(30, Color.white);
        var label = TextStyle(18, Color.white);
        if (finished)
        {
            Fill(new Rect(390, 294, 500, 132), panel);
            GUI.Label(new Rect(390, 310, 500, 52), won ? "Vitória" : "Derrota", title);
            GUI.Label(new Rect(390, 366, 500, 36), "F10    Voltar à escolha de arma", caption);
        }
        else
        {
            Fill(new Rect(100, 48, 1080, 234), panel);
            GUI.Label(new Rect(100, 60, 1080, 26), "TREINO   /   BOSS CROMÁTICO", caption);
            GUI.Label(new Rect(100, 84, 1080, 44), "Escolha sua arma", title);
            for (int i = 0; i < Weapons.Length; i++)
            {
                var card = new Rect(120 + i * 210, 140, 200, 88);
                bool hover = card.Contains(Event.current.mousePosition);
                Fill(card, hover ? new Color(0.07f, 0.29f, 0.35f) : new Color(0.065f, 0.12f, 0.2f));
                Fill(new Rect(card.x, card.y, card.width, hover ? 4 : 2), aqua);
                GUI.Label(new Rect(card.x, card.y + 12, card.width, 26), (i + 1) + "   /   " + Types[i], caption);
                GUI.Label(new Rect(card.x, card.y + 37, card.width, 34), Labels[i], label);
                if (GUI.Button(card, GUIContent.none, GUIStyle.none)) Choose(i);
            }
            GUI.Label(new Rect(100, 236, 1080, 32), message ??
                "Clique ou use 1 a 5 para lutar     •     F6 / F7   Pular fase     •     F10   Reiniciar", caption);
        }
        GUI.matrix = old;
    }

#if UNITY_EDITOR
    // A troca comum de cena preserva o Player e vários HUDs via DontDestroyOnLoad.
    // Reiniciar o Play Mode também limpa os buffs, projéteis e timers da tentativa anterior.
    private const string RetryKey = "LeavingPlerotus.BossArena.Retry";

    private void RestartPractice()
    {
        SessionState.SetString(RetryKey, gameObject.scene.path);
        EditorApplication.ExitPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void ListenForRetry()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredEditMode) return;
        string path = SessionState.GetString(RetryKey, "");
        if (string.IsNullOrEmpty(path)) return;
        SessionState.EraseString(RetryKey);
        if (SceneManager.GetActiveScene().path == path) EditorApplication.EnterPlaymode();
    }
#endif
}
