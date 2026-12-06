using UnityEngine;

/// <summary>
/// Painel Sandbox na tela (aperte F8 no Play Mode) para controlar o Boss livremente:
///  • Ativar Fase 2 / Fase 3 com 1 clique
///  • Pausar/Ligar a IA do Boss (Modo Sandbox)
///  • Testar Walk e Sprint isolados (no lugar ou ida e volta real)
///  • Disparar CADA ataque da Fase 2 e Fase 3 individualmente
///  • Controlar câmera lenta (0.25x / 0.5x / 1.0x) e ver o estado ao vivo do Animator!
/// </summary>
public class BossSandboxHUD : MonoBehaviour
{
    public bool panelVisible = false;
    private BossController boss;
    private Vector2 scrollPos;
    private float selectedTimeScale = 1.0f;
    private int selectedCalibTab = 3; // 0 = Swipe, 1 = Punch, 2 = Giro 360°, 3 = F3 Low, 4 = F3 Up, 5 = Grab
    private GUIStyle headerStyle;
    private GUIStyle sectionStyle;
    private GUIStyle infoStyle;
    private GUIStyle btnStyle;
    private GUIStyle activeBtnStyle;
    private GUIStyle stretchOnStyle;
    private GUIStyle hitboxOnStyle;
    private GUIStyle badgeOffStyle;
    private GUIStyle miniBtnStyle;

    private void Awake()
    {
        boss = GetComponent<BossController>();
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.F8))
        {
            panelVisible = !panelVisible;
            if (panelVisible)
            {
                RunStatsManager.Instance?.MarkRunModified("sandbox F8 (Boss)");
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
            else if (selectedTimeScale < 0.99f)
            {
                SetSandboxTimeScale(1.0f);
            }
        }
#endif
    }

    private void OnDestroy()
    {
        if (selectedTimeScale < 0.99f && Time.timeScale > 0.001f)
        {
            Time.timeScale = 1.0f;
            Time.fixedDeltaTime = 0.02f;
        }
    }

    private void SetSandboxTimeScale(float scale)
    {
        selectedTimeScale = scale;
        if (Time.timeScale > 0.001f || scale > 0f)
        {
            Time.timeScale = scale;
            Time.fixedDeltaTime = 0.02f * scale;
        }
    }

    private void EnsureStyles()
    {
        if (headerStyle != null) return;

        headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        headerStyle.normal.textColor = new Color(0.35f, 0.95f, 1f);

        sectionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold
        };
        sectionStyle.normal.textColor = new Color(1f, 0.82f, 0.35f);

        infoStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            wordWrap = true
        };
        infoStyle.normal.textColor = new Color(0.88f, 0.92f, 0.98f);

        btnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 11,
            fixedHeight = 26
        };

        activeBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            fixedHeight = 26
        };
        activeBtnStyle.normal.textColor = new Color(0.35f, 1f, 0.55f);

        stretchOnStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        stretchOnStyle.normal.textColor = new Color(0.20f, 0.95f, 1f);

        hitboxOnStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        hitboxOnStyle.normal.textColor = new Color(1f, 0.25f, 0.25f);

        badgeOffStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 11,
            alignment = TextAnchor.MiddleCenter
        };
        badgeOffStyle.normal.textColor = new Color(0.55f, 0.58f, 0.62f);

        miniBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 11,
            fixedHeight = 22
        };
    }

    private void DrawSelectedAttackCalibration(
        string label,
        string sandboxAction,
        ref float stretchDelay,
        ref float stretchMult,
        ref float hitDelay,
        ref BossMeleeHitboxShape shape,
        ref float range,
        ref float halfAngle,
        ref float rectWidth)
    {
        if (GUILayout.Button($"Testar {label} Agora", activeBtnStyle))
        {
            boss.SandboxRunAction(sandboxAction);
        }

        GUILayout.Space(2);
        // 1. Momento do Estica-Braço
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Estica em: {stretchDelay:F2}s", infoStyle, GUILayout.Width(112));
        if (GUILayout.Button("-0.05", miniBtnStyle, GUILayout.Width(48))) stretchDelay = Mathf.Max(0f, Mathf.Round((stretchDelay - 0.05f) * 100f) / 100f);
        if (GUILayout.Button("+0.05", miniBtnStyle, GUILayout.Width(48))) stretchDelay = Mathf.Min(3.0f, Mathf.Round((stretchDelay + 0.05f) * 100f) / 100f);
        GUILayout.EndHorizontal();

        // 2. Comprimento do Braço Esticado
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Tam. Braço: {stretchMult:F2}x", infoStyle, GUILayout.Width(112));
        if (GUILayout.Button("-0.20", miniBtnStyle, GUILayout.Width(48))) stretchMult = Mathf.Max(1.0f, Mathf.Round((stretchMult - 0.20f) * 100f) / 100f);
        if (GUILayout.Button("+0.20", miniBtnStyle, GUILayout.Width(48))) stretchMult = Mathf.Min(5.5f, Mathf.Round((stretchMult + 0.20f) * 100f) / 100f);
        GUILayout.EndHorizontal();

        // 3. Momento da Hitbox
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Hitbox em: {hitDelay:F2}s", infoStyle, GUILayout.Width(112));
        if (GUILayout.Button("-0.05", miniBtnStyle, GUILayout.Width(48))) hitDelay = Mathf.Max(0.05f, Mathf.Round((hitDelay - 0.05f) * 100f) / 100f);
        if (GUILayout.Button("+0.05", miniBtnStyle, GUILayout.Width(48))) hitDelay = Mathf.Min(3.2f, Mathf.Round((hitDelay + 0.05f) * 100f) / 100f);
        GUILayout.EndHorizontal();

        // 4. Formato da Hitbox (Cone / Retângulo / Círculo)
        GUILayout.BeginHorizontal();
        GUILayout.Label("Formato:", infoStyle, GUILayout.Width(56));
        if (GUILayout.Button("Cone", shape == BossMeleeHitboxShape.ConeArc ? activeBtnStyle : miniBtnStyle)) shape = BossMeleeHitboxShape.ConeArc;
        if (GUILayout.Button("Retâng.", shape == BossMeleeHitboxShape.Rectangle ? activeBtnStyle : miniBtnStyle)) shape = BossMeleeHitboxShape.Rectangle;
        if (GUILayout.Button("Círculo", shape == BossMeleeHitboxShape.Circle ? activeBtnStyle : miniBtnStyle)) shape = BossMeleeHitboxShape.Circle;
        GUILayout.EndHorizontal();

        // 5. Range (Alcance / Raio)
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Range: {range:F1}m", infoStyle, GUILayout.Width(112));
        if (GUILayout.Button("-0.3m", miniBtnStyle, GUILayout.Width(48))) range = Mathf.Max(2.0f, Mathf.Round((range - 0.3f) * 10f) / 10f);
        if (GUILayout.Button("+0.3m", miniBtnStyle, GUILayout.Width(48))) range = Mathf.Min(14.0f, Mathf.Round((range + 0.3f) * 10f) / 10f);
        GUILayout.EndHorizontal();

        // 6. Largura (Retângulo) ou Ângulo (Cone)
        if (shape == BossMeleeHitboxShape.Rectangle)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Largura: {rectWidth:F1}m", infoStyle, GUILayout.Width(112));
            if (GUILayout.Button("-0.2m", miniBtnStyle, GUILayout.Width(48))) rectWidth = Mathf.Max(0.8f, Mathf.Round((rectWidth - 0.2f) * 10f) / 10f);
            if (GUILayout.Button("+0.2m", miniBtnStyle, GUILayout.Width(48))) rectWidth = Mathf.Min(10.0f, Mathf.Round((rectWidth + 0.2f) * 10f) / 10f);
            GUILayout.EndHorizontal();
        }
        else if (shape == BossMeleeHitboxShape.ConeArc)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Ângulo: {(halfAngle * 2f):F0}°", infoStyle, GUILayout.Width(112));
            if (GUILayout.Button("-10°", miniBtnStyle, GUILayout.Width(48))) halfAngle = Mathf.Max(15f, halfAngle - 5f);
            if (GUILayout.Button("+10°", miniBtnStyle, GUILayout.Width(48))) halfAngle = Mathf.Min(180f, halfAngle + 5f);
            GUILayout.EndHorizontal();
        }

        GUILayout.Space(4);
    }

    private void OnGUI()
    {
#if UNITY_EDITOR
        if (boss == null) boss = GetComponent<BossController>();
        if (boss == null) return;

        EnsureStyles();

        // Badge discreto no canto superior direito lembrando o atalho F8
        if (!panelVisible)
        {
            GUI.Box(new Rect(Screen.width - 215, 10, 205, 26), "[F8] Abrir Painel Sandbox do Boss");
            return;
        }

        float panelW = 315f;
        float panelH = Mathf.Min(Screen.height - 24f, 700f);
        Rect panelRect = new Rect(Screen.width - panelW - 12f, 12f, panelW, panelH);

        GUI.Box(panelRect, "");
        GUILayout.BeginArea(new Rect(panelRect.x + 8, panelRect.y + 8, panelRect.width - 16, panelRect.height - 16));

        GUILayout.Label("BOSS SANDBOX CONTROL [F8]", headerStyle);

        // Telemetria ao vivo do Boss e do Animator
        string animStateName = "---";
        float animNorm = 0f;
        if (boss.animator != null && boss.animator.isActiveAndEnabled && boss.animator.runtimeAnimatorController != null)
        {
            AnimatorStateInfo st = boss.animator.GetCurrentAnimatorStateInfo(0);
            animNorm = st.normalizedTime;
            animStateName = boss.GetCurrentAnimatorStateDebugName();
        }
        float speedNow = (boss.agent != null && boss.agent.enabled) ? boss.agent.velocity.magnitude : 0f;
        float distPlayer = boss.playerTransform != null
            ? Vector3.Distance(new Vector3(boss.transform.position.x, 0f, boss.transform.position.z),
                               new Vector3(boss.playerTransform.position.x, 0f, boss.playerTransform.position.z))
            : -1f;

        GUILayout.Label(
            $"Fase: {boss.CurrentPhase} | IA: {(boss.OverrideMovement ? "PAUSADA (Sandbox)" : "ATIVA")}\n" +
            $"Anim: {animStateName} ({animNorm:F2}) | Vel: {speedNow:F1} m/s | Dist: {distPlayer:F1}m\n" +
            $"Golpe: {boss.DebugActiveAttackName} | Tempo: {boss.DebugAttackElapsed:F2}s",
            infoStyle);

        // Indicadores visuais instantâneos: acendem em CIANO quando o braço estica e VERMELHO quando a Hitbox dá dano!
        GUILayout.BeginHorizontal();
        GUILayout.Box(boss.DebugIsArmStretching ? "BRAÇO ESTICANDO!" : "Braço normal",
            boss.DebugIsArmStretching ? stretchOnStyle : badgeOffStyle);
        GUILayout.Box(boss.DebugIsHitboxLive ? "HITBOX ATIVA!" : "Hitbox desligada",
            boss.DebugIsHitboxLive ? hitboxOnStyle : badgeOffStyle);
        GUILayout.EndHorizontal();

        GUILayout.Space(4);

        scrollPos = GUILayout.BeginScrollView(scrollPos);

        // === CONTROLE DE FASE E IA ===
        GUILayout.Label("1. Fase, IA e Câmera Lenta", sectionStyle);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Ir p/ Fase 2 (F6)", btnStyle))
        {
            boss.DebugSkipToPhase(2);
            boss.SandboxSetPausedAI(true);
        }
        if (GUILayout.Button("Ir p/ Fase 3 (F7)", btnStyle))
        {
            boss.DebugSkipToPhase(3);
            boss.SandboxSetPausedAI(true);
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(boss.OverrideMovement ? "IA: PAUSADA (Ligar)" : "IA: ATIVA (Pausar)", boss.OverrideMovement ? activeBtnStyle : btnStyle))
        {
            boss.SandboxSetPausedAI(!boss.OverrideMovement);
        }
        if (GUILayout.Button("Parar Tudo (Idle)", btnStyle))
        {
            boss.SandboxStopAll();
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Trazer Boss p/ Frente", btnStyle))
        {
            boss.SandboxBringNearPlayer(5.5f);
        }
        if (GUILayout.Button("Fechar [F8]", btnStyle))
        {
            panelVisible = false;
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("0.25x", Mathf.Approximately(selectedTimeScale, 0.25f) ? activeBtnStyle : btnStyle)) SetSandboxTimeScale(0.25f);
        if (GUILayout.Button("0.5x", Mathf.Approximately(selectedTimeScale, 0.5f) ? activeBtnStyle : btnStyle)) SetSandboxTimeScale(0.5f);
        if (GUILayout.Button("1.0x", Mathf.Approximately(selectedTimeScale, 1.0f) ? activeBtnStyle : btnStyle)) SetSandboxTimeScale(1.0f);
        GUILayout.EndHorizontal();

        GUILayout.Space(6);

        // === LOCOMOÇÃO ISOLADA (Sprint removido — apenas Walk!) ===
        GUILayout.Label("2. Testar Caminhada (Walk)", sectionStyle);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Walk (No Lugar)", btnStyle)) boss.SandboxStartLocomotionTest(sprint: false, moveBackAndForth: false);
        if (GUILayout.Button("Walk (Ida/Volta)", btnStyle)) boss.SandboxStartLocomotionTest(sprint: false, moveBackAndForth: true);
        GUILayout.EndHorizontal();

        GUILayout.Space(6);

        // === CALIBRAÇÃO RÁPIDA DE SWIPE / PUNCH / GIRO 360° (ABAS LIMPAS) ===
        GUILayout.Label("3. Calibrar Braço & Hitbox (Ao Vivo)", sectionStyle);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(
                boss.showGroundTelegraphs ? "Chão (Telegraphs): ON" : "Chão (Telegraphs): OFF",
                boss.showGroundTelegraphs ? activeBtnStyle : btnStyle))
        {
            boss.showGroundTelegraphs = !boss.showGroundTelegraphs;
        }
        if (GUILayout.Button(
                boss.showMeleeHitboxDebug ? "Hitbox 3D: ON" : "Hitbox 3D: OFF",
                boss.showMeleeHitboxDebug ? activeBtnStyle : btnStyle))
        {
            boss.showMeleeHitboxDebug = !boss.showMeleeHitboxDebug;
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(3);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Grab", selectedCalibTab == 5 ? activeBtnStyle : miniBtnStyle)) selectedCalibTab = 5;
        if (GUILayout.Button("Swipe", selectedCalibTab == 0 ? activeBtnStyle : miniBtnStyle)) selectedCalibTab = 0;
        if (GUILayout.Button("Punch", selectedCalibTab == 1 ? activeBtnStyle : miniBtnStyle)) selectedCalibTab = 1;
        if (GUILayout.Button("Giro", selectedCalibTab == 2 ? activeBtnStyle : miniBtnStyle)) selectedCalibTab = 2;
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("F3: Low", selectedCalibTab == 3 ? activeBtnStyle : miniBtnStyle)) selectedCalibTab = 3;
        if (GUILayout.Button("F3: Uppercut", selectedCalibTab == 4 ? activeBtnStyle : miniBtnStyle)) selectedCalibTab = 4;
        GUILayout.EndHorizontal();
        GUILayout.Space(3);

        if (selectedCalibTab == 5)
        {
            if (GUILayout.Button("Testar GRAB Agora (SpellStunSimple)", activeBtnStyle))
            {
                boss.SandboxRunAction("Phase2_ElasticPull");
            }
            GUILayout.Space(2);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Estica/Disparo: {boss.grabArmStretchDelay:F2}s", infoStyle, GUILayout.Width(132));
            if (GUILayout.Button("-0.05", miniBtnStyle, GUILayout.Width(48)))
            {
                boss.grabArmStretchDelay = Mathf.Max(0.10f, Mathf.Round((boss.grabArmStretchDelay - 0.05f) * 100f) / 100f);
                boss.grabHitboxDelay = boss.grabArmStretchDelay;
            }
            if (GUILayout.Button("+0.05", miniBtnStyle, GUILayout.Width(48)))
            {
                boss.grabArmStretchDelay = Mathf.Min(3.0f, Mathf.Round((boss.grabArmStretchDelay + 0.05f) * 100f) / 100f);
                boss.grabHitboxDelay = boss.grabArmStretchDelay;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Tam. Braço: {boss.grabArmStretchMultiplier:F2}x", infoStyle, GUILayout.Width(132));
            if (GUILayout.Button("-0.20", miniBtnStyle, GUILayout.Width(48))) boss.grabArmStretchMultiplier = Mathf.Max(1.0f, Mathf.Round((boss.grabArmStretchMultiplier - 0.20f) * 100f) / 100f);
            if (GUILayout.Button("+0.20", miniBtnStyle, GUILayout.Width(48))) boss.grabArmStretchMultiplier = Mathf.Min(8.0f, Mathf.Round((boss.grabArmStretchMultiplier + 0.20f) * 100f) / 100f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Range (Chão): {boss.grabRange:F1}m", infoStyle, GUILayout.Width(132));
            if (GUILayout.Button("-0.5m", miniBtnStyle, GUILayout.Width(48))) boss.grabRange = Mathf.Max(3.0f, Mathf.Round((boss.grabRange - 0.5f) * 10f) / 10f);
            if (GUILayout.Button("+0.5m", miniBtnStyle, GUILayout.Width(48))) boss.grabRange = Mathf.Min(24.0f, Mathf.Round((boss.grabRange + 0.5f) * 10f) / 10f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Largura: {boss.grabWidth:F1}m", infoStyle, GUILayout.Width(132));
            if (GUILayout.Button("-0.2m", miniBtnStyle, GUILayout.Width(48))) boss.grabWidth = Mathf.Max(0.8f, Mathf.Round((boss.grabWidth - 0.2f) * 10f) / 10f);
            if (GUILayout.Button("+0.2m", miniBtnStyle, GUILayout.Width(48))) boss.grabWidth = Mathf.Min(6.0f, Mathf.Round((boss.grabWidth + 0.2f) * 10f) / 10f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Vel. Anim: {boss.grabAnimSpeed:F2}x", infoStyle, GUILayout.Width(132));
            if (GUILayout.Button("-0.10", miniBtnStyle, GUILayout.Width(48))) boss.grabAnimSpeed = Mathf.Max(0.50f, Mathf.Round((boss.grabAnimSpeed - 0.10f) * 100f) / 100f);
            if (GUILayout.Button("+0.10", miniBtnStyle, GUILayout.Width(48))) boss.grabAnimSpeed = Mathf.Min(2.0f, Mathf.Round((boss.grabAnimSpeed + 0.10f) * 100f) / 100f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Braço:", infoStyle, GUILayout.Width(56));
            if (GUILayout.Button("Direito", boss.grabUseRightArm ? activeBtnStyle : miniBtnStyle)) boss.grabUseRightArm = true;
            if (GUILayout.Button("Esquerdo", !boss.grabUseRightArm ? activeBtnStyle : miniBtnStyle)) boss.grabUseRightArm = false;
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
        }
        else if (selectedCalibTab == 0)
        {
            DrawSelectedAttackCalibration(
                "SWIPE", "Phase2_Swipe",
                ref boss.swipeArmStretchDelay, ref boss.swipeArmStretchMultiplier,
                ref boss.swipeVfxAndHitboxDelay, ref boss.swipeHitboxShape,
                ref boss.swipeHitRange, ref boss.swipeHitHalfAngle, ref boss.swipeRectWidth);
        }
        else if (selectedCalibTab == 1)
        {
            DrawSelectedAttackCalibration(
                "PUNCH", "Phase2_Punch",
                ref boss.punchArmStretchDelay, ref boss.punchArmStretchMultiplier,
                ref boss.punchVfxAndHitboxDelay, ref boss.punchHitboxShape,
                ref boss.punchHitRange, ref boss.punchHitHalfAngle, ref boss.punchRectWidth);
        }
        else if (selectedCalibTab == 2)
        {
            DrawSelectedAttackCalibration(
                "GIRO 360°", "Phase2_Spin360",
                ref boss.spin360ArmStretchDelay, ref boss.spin360ArmStretchMultiplier,
                ref boss.spin360VfxAndHitboxDelay, ref boss.spin360HitboxShape,
                ref boss.spin360HitRadius, ref boss.spin360HitHalfAngle, ref boss.spin360RectWidth);
        }
        else if (selectedCalibTab == 3)
        {
            DrawSelectedAttackCalibration(
                "F3 LOW", "Phase3_LowSolo",
                ref boss.p3LowArmStretchDelay, ref boss.p3LowArmStretchMultiplier,
                ref boss.p3LowVfxAndHitboxDelay, ref boss.p3LowHitboxShape,
                ref boss.p3LowHitRange, ref boss.p3LowHitHalfAngle, ref boss.p3LowRectWidth);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Dur. Estica: {boss.p3LowArmStretchDuration:F2}s", infoStyle, GUILayout.Width(124));
            if (GUILayout.Button("-0.05", miniBtnStyle, GUILayout.Width(48))) boss.p3LowArmStretchDuration = Mathf.Max(0.15f, Mathf.Round((boss.p3LowArmStretchDuration - 0.05f) * 100f) / 100f);
            if (GUILayout.Button("+0.05", miniBtnStyle, GUILayout.Width(48))) boss.p3LowArmStretchDuration = Mathf.Min(2.0f, Mathf.Round((boss.p3LowArmStretchDuration + 0.05f) * 100f) / 100f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Vel. Anim: {boss.p3LowAnimSpeed:F2}x", infoStyle, GUILayout.Width(124));
            if (GUILayout.Button("-0.10", miniBtnStyle, GUILayout.Width(48))) boss.p3LowAnimSpeed = Mathf.Max(0.50f, Mathf.Round((boss.p3LowAnimSpeed - 0.10f) * 100f) / 100f);
            if (GUILayout.Button("+0.10", miniBtnStyle, GUILayout.Width(48))) boss.p3LowAnimSpeed = Mathf.Min(2.0f, Mathf.Round((boss.p3LowAnimSpeed + 0.10f) * 100f) / 100f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Braço:", infoStyle, GUILayout.Width(48));
            if (GUILayout.Button("Dir", boss.p3LowStretchArmMode == 0 ? activeBtnStyle : miniBtnStyle)) boss.p3LowStretchArmMode = 0;
            if (GUILayout.Button("Esq", boss.p3LowStretchArmMode == 1 ? activeBtnStyle : miniBtnStyle)) boss.p3LowStretchArmMode = 1;
            if (GUILayout.Button("Ambos", boss.p3LowStretchArmMode == 2 ? activeBtnStyle : miniBtnStyle)) boss.p3LowStretchArmMode = 2;
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
        }
        else
        {
            DrawSelectedAttackCalibration(
                "F3 UPPERCUT", "Phase3_UppercutSolo",
                ref boss.p3UpArmStretchDelay, ref boss.p3UpArmStretchMultiplier,
                ref boss.p3UpVfxAndHitboxDelay, ref boss.p3UpHitboxShape,
                ref boss.p3UpHitRange, ref boss.p3UpHitHalfAngle, ref boss.p3UpRectWidth);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Dur. Estica: {boss.p3UpArmStretchDuration:F2}s", infoStyle, GUILayout.Width(124));
            if (GUILayout.Button("-0.05", miniBtnStyle, GUILayout.Width(48))) boss.p3UpArmStretchDuration = Mathf.Max(0.15f, Mathf.Round((boss.p3UpArmStretchDuration - 0.05f) * 100f) / 100f);
            if (GUILayout.Button("+0.05", miniBtnStyle, GUILayout.Width(48))) boss.p3UpArmStretchDuration = Mathf.Min(2.0f, Mathf.Round((boss.p3UpArmStretchDuration + 0.05f) * 100f) / 100f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Vel. Anim: {boss.p3UpAnimSpeed:F2}x", infoStyle, GUILayout.Width(124));
            if (GUILayout.Button("-0.10", miniBtnStyle, GUILayout.Width(48))) boss.p3UpAnimSpeed = Mathf.Max(0.50f, Mathf.Round((boss.p3UpAnimSpeed - 0.10f) * 100f) / 100f);
            if (GUILayout.Button("+0.10", miniBtnStyle, GUILayout.Width(48))) boss.p3UpAnimSpeed = Mathf.Min(2.0f, Mathf.Round((boss.p3UpAnimSpeed + 0.10f) * 100f) / 100f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Braço:", infoStyle, GUILayout.Width(48));
            if (GUILayout.Button("Dir", boss.p3UpStretchArmMode == 0 ? activeBtnStyle : miniBtnStyle)) boss.p3UpStretchArmMode = 0;
            if (GUILayout.Button("Esq", boss.p3UpStretchArmMode == 1 ? activeBtnStyle : miniBtnStyle)) boss.p3UpStretchArmMode = 1;
            if (GUILayout.Button("Ambos", boss.p3UpStretchArmMode == 2 ? activeBtnStyle : miniBtnStyle)) boss.p3UpStretchArmMode = 2;
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
        }

        if (GUILayout.Button("Imprimir Valores no Console", miniBtnStyle))
        {
            string ArmName(int m) => m == 0 ? "Direito" : (m == 1 ? "Esquerdo" : "Ambos");
            Debug.Log(
                $"[BOSS CALIBRAÇÃO SALVA]\n" +
                $"GRAB    -> Estica: {boss.grabArmStretchDelay:F2}s ({boss.grabArmStretchMultiplier:F2}x) | Disparo: {boss.grabHitboxDelay:F2}s | Range: {boss.grabRange:F1}m | Larg: {boss.grabWidth:F1}m | VelAnim: {boss.grabAnimSpeed:F2}x | Braço: {(boss.grabUseRightArm ? "Direito" : "Esquerdo")}\n" +
                $"SWIPE   -> Estica: {boss.swipeArmStretchDelay:F2}s ({boss.swipeArmStretchMultiplier:F2}x) | Hitbox: {boss.swipeVfxAndHitboxDelay:F2}s | Formato: {boss.swipeHitboxShape} | Range: {boss.swipeHitRange:F1}m | Âng: {boss.swipeHitHalfAngle * 2f:F0}° | Larg: {boss.swipeRectWidth:F1}m\n" +
                $"PUNCH   -> Estica: {boss.punchArmStretchDelay:F2}s ({boss.punchArmStretchMultiplier:F2}x) | Hitbox: {boss.punchVfxAndHitboxDelay:F2}s | Formato: {boss.punchHitboxShape} | Range: {boss.punchHitRange:F1}m | Âng: {boss.punchHitHalfAngle * 2f:F0}° | Larg: {boss.punchRectWidth:F1}m\n" +
                $"GIRO360 -> Estica: {boss.spin360ArmStretchDelay:F2}s ({boss.spin360ArmStretchMultiplier:F2}x) | Hitbox: {boss.spin360VfxAndHitboxDelay:F2}s | Formato: {boss.spin360HitboxShape} | Range: {boss.spin360HitRadius:F1}m | Âng: {boss.spin360HitHalfAngle * 2f:F0}° | Larg: {boss.spin360RectWidth:F1}m\n" +
                $"F3 LOW  -> Estica: {boss.p3LowArmStretchDelay:F2}s (dur {boss.p3LowArmStretchDuration:F2}s, {boss.p3LowArmStretchMultiplier:F2}x, {ArmName(boss.p3LowStretchArmMode)}) | VelAnim: {boss.p3LowAnimSpeed:F2}x | Hitbox: {boss.p3LowVfxAndHitboxDelay:F2}s | Formato: {boss.p3LowHitboxShape} | Range: {boss.p3LowHitRange:F1}m | Âng: {boss.p3LowHitHalfAngle * 2f:F0}° | Larg: {boss.p3LowRectWidth:F1}m\n" +
                $"F3 UP   -> Estica: {boss.p3UpArmStretchDelay:F2}s (dur {boss.p3UpArmStretchDuration:F2}s, {boss.p3UpArmStretchMultiplier:F2}x, {ArmName(boss.p3UpStretchArmMode)}) | VelAnim: {boss.p3UpAnimSpeed:F2}x | Hitbox: {boss.p3UpVfxAndHitboxDelay:F2}s | Formato: {boss.p3UpHitboxShape} | Range: {boss.p3UpHitRange:F1}m | Âng: {boss.p3UpHitHalfAngle * 2f:F0}° | Larg: {boss.p3UpRectWidth:F1}m");
        }

        GUILayout.Space(6);

        // === ATAQUES FASE 2 ===
        GUILayout.Label("4. Ataques — Fase 2 (1 por 1)", sectionStyle);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Swipe (Estica Braço)", btnStyle)) boss.SandboxRunAction("Phase2_Swipe");
        if (GUILayout.Button("Punch (Estica Braço)", btnStyle)) boss.SandboxRunAction("Phase2_Punch");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Punch -> Giro 360°", btnStyle)) boss.SandboxRunAction("Phase2_Combo12");
        if (GUILayout.Button("Giro 360° (Braços)", btnStyle)) boss.SandboxRunAction("Phase2_Spin360");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Stomp (Dano Imediato)", btnStyle)) boss.SandboxRunAction("Phase2_Stomp");
        if (GUILayout.Button($"Jump Attack ({boss.jumpAttackRadius:F1}m AoE)", btnStyle)) boss.SandboxRunAction("Phase2_Jump");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Rajada Star (PowerUp+5)", btnStyle)) boss.SandboxRunAction("Phase2_Barrage");
        if (GUILayout.Button("SharpBlur -> Giro 360°", btnStyle)) boss.SandboxRunAction("Phase2_Teleport");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Espinhos: Aleatório", btnStyle)) boss.SandboxRunAction("Phase2_SpikesRandom");
        if (GUILayout.Button("Espinhos: 3 Anéis", btnStyle)) boss.SandboxRunAction("Phase2_SpikesRings");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Espinhos: Estrela 6x", btnStyle)) boss.SandboxRunAction("Phase2_SpikesStar");
        if (GUILayout.Button("Linha Espinhos (45m!)", btnStyle)) boss.SandboxRunAction("Phase2_SpikeLine");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Stun do Céu", btnStyle)) boss.SandboxRunAction("Phase2_SkyStun");
        if (GUILayout.Button("Caçada Espelhos", btnStyle)) boss.SandboxRunAction("Phase2_MirrorHunt");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Puxão Elástico (Grab!)", activeBtnStyle)) boss.SandboxRunAction("Phase2_ElasticPull");
        if (GUILayout.Button("Poise Break (Aura)", btnStyle)) boss.SandboxRunAction("Phase2_PoiseBreak");
        GUILayout.EndHorizontal();

        GUILayout.Space(6);

        // === ATAQUES FASE 3 (MOVESET REFINADO — PÂNTANO DAS RAÍZES QUÍMICAS!) ===
        GUILayout.Label($"5. Ataques — Fase 3 {(boss.IsPhase3FrenzyActive ? "[FRENESI ATIVO!]" : "(1 por 1)")}", sectionStyle);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Low Attack (Solo)", btnStyle)) boss.SandboxRunAction("Phase3_LowSolo");
        if (GUILayout.Button("Uppercut (Solo)", btnStyle)) boss.SandboxRunAction("Phase3_UppercutSolo");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Combo Elástico", btnStyle)) boss.SandboxRunAction("Phase3_Combo");
        if (GUILayout.Button("Bote Tático (Shunpo!)", activeBtnStyle)) boss.SandboxRunAction("Phase3_VineLunge");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Cuspe: Leque 2.0", btnStyle)) boss.SandboxRunAction("Phase3_AcidSpit");
        if (GUILayout.Button("Cuspe: Rajada 3x", btnStyle)) boss.SandboxRunAction("Phase3_AcidBurst");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Bomba Miasma (5m)", activeBtnStyle)) boss.SandboxRunAction("Phase3_SmokeBarrage");
        if (GUILayout.Button("Sopro Ácido (18.5m)", activeBtnStyle)) boss.SandboxRunAction("Phase3_AcidBreath");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Raízes Área (5x)", activeBtnStyle)) boss.SandboxRunAction("Phase3_ChasingRootsAoE");
        if (GUILayout.Button("Prisão Cipós (Bioma 2)", activeBtnStyle)) boss.SandboxRunAction("Phase3_VineCage");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Burrow (Crouch+Jump)", activeBtnStyle)) boss.SandboxRunAction("Phase3_BurrowAmbush");
        if (GUILayout.Button("Raio Essência (Raro)", activeBtnStyle)) boss.SandboxRunAction("Phase3_EssenceBeam");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Raízes (Tridente)", btnStyle)) boss.SandboxRunAction("Phase3_ToxicRoots");
        if (GUILayout.Button("Taunt (Peito)", btnStyle)) boss.SandboxRunAction("Phase3_Taunt");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Block Dir", miniBtnStyle)) boss.SandboxRunAction("Phase3_BlockRight");
        if (GUILayout.Button("Block Esq", miniBtnStyle)) boss.SandboxRunAction("Phase3_BlockLeft");
        if (GUILayout.Button("Block Erro", miniBtnStyle)) boss.SandboxRunAction("Phase3_BlockBreak");
        if (GUILayout.Button("Dodge", miniBtnStyle)) boss.SandboxRunAction("Phase3_Dodge");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Ativar Frenesi (Cry)", boss.IsPhase3FrenzyActive ? activeBtnStyle : btnStyle)) boss.SandboxRunAction("Phase3_TriggerFrenzy");
        if (GUILayout.Button("Limpar Poças/Smokes", miniBtnStyle)) boss.SandboxRunAction("Phase3_CleanupHazards");
        GUILayout.EndHorizontal();

        GUILayout.EndScrollView();
        GUILayout.EndArea();
#endif
    }
}
