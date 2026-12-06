using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sistema Procedural de Estiramento Elástico de Braço (Boss Arm Stretch).
/// Funciona tanto na Fase 2 (visualPhase2) quanto na Fase 3 (visualPhase3)!
/// Permite calibrar em tempo real no Inspector o Delay de início, a Duração total e a Força do estiramento.
/// </summary>
public class BossArmStretch : MonoBehaviour
{
    [Header("⚙️ Configurações Gerais")]
    [Tooltip("Ativa ou desativa o efeito de braço esticando.")]
    public bool enableStretch = true;

    [Header("Calibracao Fase 2: Swipe, Punch e Giro 360")]
    [Range(0.0f, 2.5f)] public float swipeStartDelay = 0.29f;
    [Range(0.2f, 2.0f)] public float swipeDuration = 0.46f;
    [Range(1.2f, 5.0f)] public float swipeMultiplier = 2.05f;

    [Range(0.0f, 2.5f)] public float punchStartDelay = 0.88f;
    [Range(0.2f, 2.0f)] public float punchDuration = 0.48f;
    [Range(1.2f, 5.0f)] public float punchMultiplier = 2.05f;

    [Range(0.0f, 2.5f)] public float spin360StartDelay = 0.27f;
    [Range(0.2f, 2.0f)] public float spin360Duration = 0.62f;
    [Range(1.2f, 5.0f)] public float spin360Multiplier = 2.00f;

    [Header("Calibracao Fase 3: Ataque Basico Baixo (bossLowAttack)")]
    [Tooltip("Tempo de espera (em segundos) antes do braço começar a esticar (espera o recuo da pose).")]
    [Range(0.0f, 1.5f)] public float lowAttackStartDelay = 0.56f;

    [Tooltip("Duração total do ciclo elástico do Ataque Baixo.")]
    [Range(0.2f, 2.0f)] public float lowAttackDuration = 0.56f;

    [Tooltip("Comprimento máximo do antebraço no ápice do Ataque Baixo.")]
    [Range(1.2f, 5.0f)] public float lowAttackMultiplier = 2.20f;

    [Header("Calibracao: Ataque Baixo Uppercut (bossUpAttack)")]
    [Tooltip("Tempo de espera (em segundos) antes do braço começar a esticar (espera o agachamento e preparação do soco).")]
    [Range(0.0f, 1.5f)] public float upAttackStartDelay = 0.68f;

    [Tooltip("Duração total do ciclo elástico do Uppercut.")]
    [Range(0.2f, 2.0f)] public float upAttackDuration = 0.52f;

    [Tooltip("Comprimento máximo do antebraço no ápice do Uppercut.")]
    [Range(1.2f, 5.0f)] public float upAttackMultiplier = 2.50f;

    [Header("Curva de Interpolacao Elastica")]
    [Tooltip("Se ativado, usa a AnimationCurve abaixo para controlar a aceleracao/desaceleracao do elastico.")]
    public bool useCustomCurve = false;
    public AnimationCurve customStretchCurve;

    [Header("🦴 Ossos do Braço Direito - Fase 3 (Auto-detectados)")]
    public Transform rightUpperArm;
    public Transform rightForeArm;
    public Transform rightHand;

    [Header("🦴 Ossos do Braço Esquerdo - Fase 3 (Auto-detectados)")]
    public Transform leftUpperArm;
    public Transform leftForeArm;
    public Transform leftHand;

    // Estados de interpolação em tempo real
    private float currentRightStretch = 1.0f;
    private float currentLeftStretch = 1.0f;
    private bool isManualRightStretch = false;
    private bool isManualLeftStretch = false;
    private bool aimRightArm = false;
    private bool aimLeftArm = false;
    private Vector3 rightArmAimTarget;
    private Vector3 leftArmAimTarget;
    private float rightArmAimWeight = 0f;
    private float leftArmAimWeight = 0f;
    public bool IsStretching => currentRightStretch > 1.02f || currentLeftStretch > 1.02f;

    /// <summary>
    /// Disparado ao final de LateUpdate(), EXATAMENTE após o estiramento dos ossos ter sido aplicado neste frame.
    /// Permite colar VFX/chicotes 100% na palma da mão esticada sem 1 frame de atraso!
    /// </summary>
    public event System.Action OnPostStretchLateUpdate;

    private Coroutine rightStretchRoutine;
    private Coroutine leftStretchRoutine;

    // Cache de posições locais padrão
    private Vector3 defaultRightForeArmLocalPos = Vector3.zero;
    private Vector3 defaultRightHandLocalPos = Vector3.zero;
    private Vector3 defaultLeftForeArmLocalPos = Vector3.zero;
    private Vector3 defaultLeftHandLocalPos = Vector3.zero;

    private void Awake()
    {
        if (customStretchCurve == null || customStretchCurve.length == 0)
        {
            customStretchCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 0f);
        }
        FindBones();
    }

    private void Start()
    {
        FindBones();
    }

    private void OnEnable()
    {
        FindBones();
    }

    /// <summary>
    /// Auto-detecta os ossos dos braços no modelo visual ATIVO (Fase 2 ou Fase 3).
    /// </summary>
    public void FindBones(GameObject targetRoot = null)
    {
        ResetAllBoneScales();
        Transform searchRoot = null;

        if (targetRoot != null)
        {
            searchRoot = targetRoot.transform;
        }
        else
        {
            var boss = GetComponent<BossController>();
            if (boss == null) boss = GetComponentInParent<BossController>();
            if (boss != null)
            {
                if (boss.visualPhase3 != null && boss.visualPhase3.activeInHierarchy)
                    searchRoot = boss.visualPhase3.transform;
                else if (boss.visualPhase2 != null && boss.visualPhase2.activeInHierarchy)
                    searchRoot = boss.visualPhase2.transform;
                else if (boss.CurrentPhase >= 3 && boss.visualPhase3 != null)
                    searchRoot = boss.visualPhase3.transform;
                else if (boss.visualPhase2 != null)
                    searchRoot = boss.visualPhase2.transform;
            }
            else
            {
                searchRoot = transform.Find("Phase 2") ?? transform.Find("IdleNovoBoss") ?? transform.Find("Neutral Idle") ?? transform.Find("Fase3");
            }
        }

        if (searchRoot == null) searchRoot = transform;

        // Limpa para não manter ossos antigos de outra fase
        rightUpperArm = null;
        rightForeArm = null;
        rightHand = null;
        leftUpperArm = null;
        leftForeArm = null;
        leftHand = null;

        Transform[] allChildren = searchRoot.GetComponentsInChildren<Transform>(true);

        foreach (Transform t in allChildren)
        {
            string n = t.name.ToLower();

            // Braço Direito
            if (rightUpperArm == null && (n.Contains("rightarm") || n.Contains("arm_r") || n.Contains("upperarm.r")) && !n.Contains("fore"))
                rightUpperArm = t;
            else if (rightForeArm == null && (n.Contains("rightforearm") || n.Contains("forearm_r") || n.Contains("forearm.r") || n.Contains("lowerarm_r")))
                rightForeArm = t;
            else if (rightHand == null && (n.Contains("righthand") || n.Contains("hand_r") || n.Contains("hand.r")) && !n.Contains("thumb") && !n.Contains("index") && !n.Contains("middle") && !n.Contains("ring") && !n.Contains("pinky"))
                rightHand = t;

            // Braço Esquerdo
            if (leftUpperArm == null && (n.Contains("leftarm") || n.Contains("arm_l") || n.Contains("upperarm.l")) && !n.Contains("fore"))
                leftUpperArm = t;
            else if (leftForeArm == null && (n.Contains("leftforearm") || n.Contains("forearm_l") || n.Contains("forearm.l") || n.Contains("lowerarm_l")))
                leftForeArm = t;
            else if (leftHand == null && (n.Contains("lefthand") || n.Contains("hand_l") || n.Contains("hand.l")) && !n.Contains("thumb") && !n.Contains("index") && !n.Contains("middle") && !n.Contains("ring") && !n.Contains("pinky"))
                leftHand = t;
        }

        CacheDefaultLocalPositions();
    }

    public void ResetAllBoneScales()
    {
        isManualRightStretch = false;
        isManualLeftStretch = false;
        aimRightArm = false;
        aimLeftArm = false;
        rightArmAimWeight = 0f;
        leftArmAimWeight = 0f;
        currentRightStretch = 1.0f;
        currentLeftStretch = 1.0f;
        if (rightStretchRoutine != null) { StopCoroutine(rightStretchRoutine); rightStretchRoutine = null; }
        if (leftStretchRoutine != null) { StopCoroutine(leftStretchRoutine); leftStretchRoutine = null; }
        ResetArmScale(rightUpperArm, rightForeArm, rightHand);
        ResetArmScale(leftUpperArm, leftForeArm, leftHand);
    }

    /// <summary>
    /// Faz o braço inteiro (ombro -> antebraço -> mão) mirar proceduralmente em um ponto 3D do mundo
    /// (ex: peito do jogador, compensando a diferença de altura do Boss gigante!).
    /// </summary>
    public void SetArmAimTarget(bool isRight, Vector3 worldTarget, float weight = 1.0f)
    {
        if (rightUpperArm == null && leftUpperArm == null) FindBones();
        float w = Mathf.Clamp01(weight);
        if (isRight)
        {
            aimRightArm = w > 0.001f;
            rightArmAimTarget = worldTarget;
            rightArmAimWeight = w;
        }
        else
        {
            aimLeftArm = w > 0.001f;
            leftArmAimTarget = worldTarget;
            leftArmAimWeight = w;
        }
    }

    public void ClearArmAimTarget(bool isRight)
    {
        if (isRight)
        {
            aimRightArm = false;
            rightArmAimWeight = 0f;
        }
        else
        {
            aimLeftArm = false;
            leftArmAimWeight = 0f;
        }
    }

    /// <summary>
    /// Controla manualmente o estiramento de um braço (usado pelo Grab para segurar o braço esticado
    /// e recolher em câmera lenta exatamente junto com o jogador sendo puxado!).
    /// </summary>
    public void SetManualStretch(bool isRight, float stretchFactor)
    {
        if (!enableStretch) return;
        if (rightForeArm == null || leftForeArm == null || !rightForeArm.gameObject.activeInHierarchy)
            FindBones();

        float clamped = Mathf.Clamp(stretchFactor, 1.0f, 8.0f);
        if (isRight)
        {
            if (rightStretchRoutine != null) { StopCoroutine(rightStretchRoutine); rightStretchRoutine = null; }
            isManualRightStretch = clamped > 1.001f;
            currentRightStretch = clamped;
            if (!isManualRightStretch) ResetArmScale(rightUpperArm, rightForeArm, rightHand);
        }
        else
        {
            if (leftStretchRoutine != null) { StopCoroutine(leftStretchRoutine); leftStretchRoutine = null; }
            isManualLeftStretch = clamped > 1.001f;
            currentLeftStretch = clamped;
            if (!isManualLeftStretch) ResetArmScale(leftUpperArm, leftForeArm, leftHand);
        }
    }

    public void ClearManualStretch(bool isRight)
    {
        SetManualStretch(isRight, 1.0f);
    }

    /// <summary>
    /// Retorna a posição exata no mundo da palma/ponta da mão (já considerando o osso real esticado!).
    /// </summary>
    public Vector3 GetStretchedHandWorldPosition(bool isRight)
    {
        if (rightHand == null && leftHand == null) FindBones();
        Transform hand = isRight ? rightHand : leftHand;
        Transform foreArm = isRight ? rightForeArm : leftForeArm;
        if (hand != null)
        {
            // Avança ligeiramente do pulso para a palma/dedos ao longo do eixo antebraço -> mão
            if (foreArm != null)
            {
                Vector3 dir = hand.position - foreArm.position;
                if (dir.sqrMagnitude > 0.0001f)
                {
                    return hand.position + dir.normalized * 0.24f;
                }
            }
            return hand.position;
        }
        return transform.position + Vector3.up * 1.75f + transform.forward * 1.0f;
    }

    private static void ResetArmScale(Transform upperArm, Transform foreArm, Transform hand)
    {
        if (upperArm != null) upperArm.localScale = Vector3.one;
        if (foreArm != null) foreArm.localScale = Vector3.one;
        if (hand != null) hand.localScale = Vector3.one;
    }

    private void CacheDefaultLocalPositions()
    {
        if (rightForeArm != null) defaultRightForeArmLocalPos = rightForeArm.localPosition;
        if (rightHand != null) defaultRightHandLocalPos = rightHand.localPosition;

        if (leftForeArm != null) defaultLeftForeArmLocalPos = leftForeArm.localPosition;
        if (leftHand != null) defaultLeftHandLocalPos = leftHand.localPosition;
    }

    /// <summary>
    /// Dispara o estiramento configurado para um ataque específico (Fase 2: bossSwipe, bossPunch, bossSpin360; Fase 3: bossLowAttack, bossUpAttack).
    /// </summary>
    public void TriggerAttackStretch(string attackName, bool isRightArm = true)
    {
        if (!enableStretch) return;
        if (rightForeArm == null || leftForeArm == null || !rightForeArm.gameObject.activeInHierarchy)
            FindBones();

        float delay = 0f;
        float duration = 0.60f;
        float multiplier = 2.4f;
        bool bothArms = false;

        if (attackName == "bossSwipe" || attackName == "BossSwipe")
        {
            delay = swipeStartDelay;
            duration = swipeDuration;
            multiplier = swipeMultiplier;
            isRightArm = true;
        }
        else if (attackName == "bossPunch" || attackName == "BossPunch")
        {
            delay = punchStartDelay;
            duration = punchDuration;
            multiplier = punchMultiplier;
            isRightArm = false;
        }
        else if (attackName == "bossSpin360" || attackName == "BossSpin360")
        {
            delay = spin360StartDelay;
            duration = spin360Duration;
            multiplier = spin360Multiplier;
            bothArms = true;
        }
        else if (attackName == "bossLowAttack" || attackName == "Attack_Low")
        {
            delay = lowAttackStartDelay;
            duration = lowAttackDuration;
            multiplier = lowAttackMultiplier;
        }
        else if (attackName == "bossUpAttack" || attackName == "Attack_Uppercut")
        {
            delay = upAttackStartDelay;
            duration = upAttackDuration;
            multiplier = upAttackMultiplier;
        }

        if (bothArms)
        {
            if (rightStretchRoutine != null) StopCoroutine(rightStretchRoutine);
            if (leftStretchRoutine != null) StopCoroutine(leftStretchRoutine);
            rightStretchRoutine = StartCoroutine(AnimateElasticCycleWithDelay(true, multiplier, duration, delay));
            leftStretchRoutine = StartCoroutine(AnimateElasticCycleWithDelay(false, multiplier, duration, delay));
        }
        else if (isRightArm)
        {
            if (rightStretchRoutine != null) StopCoroutine(rightStretchRoutine);
            rightStretchRoutine = StartCoroutine(AnimateElasticCycleWithDelay(true, multiplier, duration, delay));
        }
        else
        {
            if (leftStretchRoutine != null) StopCoroutine(leftStretchRoutine);
            leftStretchRoutine = StartCoroutine(AnimateElasticCycleWithDelay(false, multiplier, duration, delay));
        }
    }

    /// <summary>
    /// Dispara o estiramento com parâmetros exatos vindos do Inspector do BossController (sem sobrescrever pelos defaults internos).
    /// </summary>
    public void TriggerCustomStretch(bool stretchRight, bool stretchLeft, float multiplier, float duration, float delay)
    {
        if (!enableStretch) return;
        if (rightForeArm == null || leftForeArm == null || !rightForeArm.gameObject.activeInHierarchy)
            FindBones();

        float safeDelay = Mathf.Max(0f, delay);
        float safeDur = Mathf.Max(0.12f, duration);
        float safeMult = Mathf.Max(1.05f, multiplier);

        if (stretchRight)
        {
            if (rightStretchRoutine != null) StopCoroutine(rightStretchRoutine);
            rightStretchRoutine = StartCoroutine(AnimateElasticCycleWithDelay(true, safeMult, safeDur, safeDelay));
        }
        if (stretchLeft)
        {
            if (leftStretchRoutine != null) StopCoroutine(leftStretchRoutine);
            leftStretchRoutine = StartCoroutine(AnimateElasticCycleWithDelay(false, safeMult, safeDur, safeDelay));
        }
    }

    public void StretchRightArm(float multiplier = 3.0f, float totalDuration = 0.75f, float delay = 0f)
    {
        if (!enableStretch) return;
        if (rightForeArm == null || !rightForeArm.gameObject.activeInHierarchy) FindBones();
        if (rightStretchRoutine != null) StopCoroutine(rightStretchRoutine);
        rightStretchRoutine = StartCoroutine(AnimateElasticCycleWithDelay(true, multiplier, totalDuration, delay));
    }

    public void StretchLeftArm(float multiplier = 3.0f, float totalDuration = 0.75f, float delay = 0f)
    {
        if (!enableStretch) return;
        if (leftForeArm == null || !leftForeArm.gameObject.activeInHierarchy) FindBones();
        if (leftStretchRoutine != null) StopCoroutine(leftStretchRoutine);
        leftStretchRoutine = StartCoroutine(AnimateElasticCycleWithDelay(false, multiplier, totalDuration, delay));
    }

    public void StretchBothArms(float multiplier = 3.0f, float totalDuration = 0.75f, float delay = 0f)
    {
        StretchRightArm(multiplier, totalDuration, delay);
        StretchLeftArm(multiplier, totalDuration, delay);
    }

    private IEnumerator AnimateElasticCycleWithDelay(bool isRight, float targetMultiplier, float duration, float delay)
    {
        // 1. Aguarda o tempo de antecipação/windup da animação
        if (delay > 0f)
        {
            yield return new WaitForSeconds(delay);
        }

        // 2. Executa a curva elástica perfeita (Início -> Ápice -> Retorno)
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            float factor = 0f;
            if (useCustomCurve && customStretchCurve != null && customStretchCurve.length > 0)
            {
                factor = customStretchCurve.Evaluate(t);
            }
            else
            {
                // Curva senoidal elástica pura (t=0 -> 0; t=0.5 -> 1.0; t=1.0 -> 0)
                float sine = Mathf.Sin(t * Mathf.PI);
                factor = Mathf.Pow(sine, 1.25f);
            }

            float stretch = Mathf.Lerp(1.0f, targetMultiplier, factor);

            if (isRight) currentRightStretch = stretch;
            else currentLeftStretch = stretch;

            yield return null;
        }

        if (isRight)
        {
            currentRightStretch = 1.0f;
            ResetArmScale(rightUpperArm, rightForeArm, rightHand);
            rightStretchRoutine = null;
        }
        else
        {
            currentLeftStretch = 1.0f;
            ResetArmScale(leftUpperArm, leftForeArm, leftHand);
            leftStretchRoutine = null;
        }
    }

    private void LateUpdate()
    {
        if (!enableStretch) return;

        // 1. Mira procedural 3D do braço (inclina ombro/antebraço/mão em direção ao peito do jogador!)
        if (aimRightArm && rightArmAimWeight > 0.001f)
        {
            ApplyArmAimRotation(rightUpperArm, rightForeArm, rightHand, rightArmAimTarget, rightArmAimWeight);
        }
        if (aimLeftArm && leftArmAimWeight > 0.001f)
        {
            ApplyArmAimRotation(leftUpperArm, leftForeArm, leftHand, leftArmAimTarget, leftArmAimWeight);
        }

        // 2. Aplica estiramento nos ossos do Braço Direito (já alinhado ao longo da mira 3D!)
        if (currentRightStretch > 1.001f)
        {
            ApplyStretchToArm(rightUpperArm, rightForeArm, rightHand, currentRightStretch, defaultRightForeArmLocalPos, defaultRightHandLocalPos);
        }

        // 3. Aplica estiramento nos ossos do Braço Esquerdo
        if (currentLeftStretch > 1.001f)
        {
            ApplyStretchToArm(leftUpperArm, leftForeArm, leftHand, currentLeftStretch, defaultLeftForeArmLocalPos, defaultLeftHandLocalPos);
        }

        OnPostStretchLateUpdate?.Invoke();
    }

    private void ApplyArmAimRotation(Transform upperArm, Transform foreArm, Transform hand, Vector3 worldTarget, float weight)
    {
        if (upperArm == null) return;
        Transform tip = hand != null ? hand : foreArm;
        if (tip == null) return;

        Vector3 curDir = tip.position - upperArm.position;
        Vector3 desiredDir = worldTarget - upperArm.position;
        if (curDir.sqrMagnitude < 0.0001f || desiredDir.sqrMagnitude < 0.0001f) return;

        curDir.Normalize();
        desiredDir.Normalize();

        // Limita o ângulo máximo (58°) para o ombro nunca dobrar de forma antinatural
        float angle = Vector3.Angle(curDir, desiredDir);
        Vector3 clampedDesired = angle > 58f
            ? Vector3.Slerp(curDir, desiredDir, 58f / angle)
            : desiredDir;

        Quaternion fullDelta = Quaternion.FromToRotation(curDir, clampedDesired);
        Quaternion blendedDelta = Quaternion.Slerp(Quaternion.identity, fullDelta, Mathf.Clamp01(weight));
        upperArm.rotation = blendedDelta * upperArm.rotation;
    }

    private void ApplyStretchToArm(Transform upperArm, Transform foreArm, Transform hand, float stretchFactor, Vector3 defaultForeArmPos, Vector3 defaultHandPos)
    {
        // 1. ANTEBRAÇO: Detecta o eixo primário do osso e estica o cilindro da malha do antebraço
        if (foreArm != null)
        {
            Vector3 boneDir = defaultHandPos != Vector3.zero ? defaultHandPos.normalized : Vector3.forward;
            float absX = Mathf.Abs(boneDir.x);
            float absY = Mathf.Abs(boneDir.y);
            float absZ = Mathf.Abs(boneDir.z);

            Vector3 foreArmScale = Vector3.one;
            if (absX >= absY && absX >= absZ)
                foreArmScale = new Vector3(stretchFactor, 1f, 1f);
            else if (absY >= absX && absY >= absZ)
                foreArmScale = new Vector3(1f, stretchFactor, 1f);
            else
                foreArmScale = new Vector3(1f, 1f, stretchFactor);

            foreArm.localScale = foreArmScale;

            // Desloca o antebraço levemente para frente acompanhando a expansão do braço
            if (defaultForeArmPos != Vector3.zero)
            {
                foreArm.localPosition = defaultForeArmPos * (1.0f + (stretchFactor - 1.0f) * 0.30f);
            }
        }

        // 2. BRAÇO SUPERIOR (Ombro ao cotovelo): Alonga suavemente para dar continuidade ao membro
        if (upperArm != null && defaultForeArmPos != Vector3.zero)
        {
            Vector3 upperDir = defaultForeArmPos.normalized;
            float uAbsX = Mathf.Abs(upperDir.x);
            float uAbsY = Mathf.Abs(upperDir.y);
            float uAbsZ = Mathf.Abs(upperDir.z);

            float upperStretch = 1.0f + (stretchFactor - 1.0f) * 0.35f;
            Vector3 upperArmScale = Vector3.one;

            if (uAbsX >= uAbsY && uAbsX >= uAbsZ)
                upperArmScale = new Vector3(upperStretch, 1f, 1f);
            else if (uAbsY >= uAbsX && uAbsY >= uAbsZ)
                upperArmScale = new Vector3(1f, upperStretch, 1f);
            else
                upperArmScale = new Vector3(1f, 1f, upperStretch);

            upperArm.localScale = upperArmScale;
        }

        // 3. MÃO: Empurrada para a frente no ápice do estiramento, mantendo o tamanho proporcional da mão (sem inflar)
        if (hand != null)
        {
            if (defaultHandPos != Vector3.zero)
            {
                hand.localPosition = defaultHandPos * stretchFactor;
            }

            // Garante que a mão permaneça com escala normal e elegante
            hand.localScale = Vector3.one;
        }
    }

    [ContextMenu("🌿 Test Low Attack Stretch")]
    public void TestLowAttack()
    {
        FindBones();
        TriggerAttackStretch("bossLowAttack");
    }

    [ContextMenu("🌿 Test Uppercut Stretch")]
    public void TestUpAttack()
    {
        FindBones();
        TriggerAttackStretch("bossUpAttack");
    }
}
