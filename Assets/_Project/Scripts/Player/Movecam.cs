using UnityEngine;

public class MoveCam : MonoBehaviour
{
    // Removi o "Singleton" complexo para evitar que a câmera se suicide.
    // Agora ela apenas existe e faz o trabalho dela na cena atual.

    [Header("Configurações do Alvo")]
    public Transform playerTransform;
    public float followSpeed = 5f;
    
    // Offset padrão
    public Vector3 offset = new Vector3(0, 10, -8); 

    [Header("Ângulo Isométrico Fixo")]
    [Tooltip("Ângulo de inclinação fixo da câmera isométrica (graus).")]
    public float basePitchAngle = 50f;

    [Header("Silhueta X-Ray Atrás de Paredes")]
    [Tooltip("Ativa automaticamente a silhueta holográfica (estilo Hades/Diablo) no Player e Inimigos quando ficam atrás de paredes altas na dungeon.")]
    public bool enableXRaySilhouette = true;
    [Tooltip("Referência direta ao shader Custom/XRaySilhouette_URP (garante inclusão em Builds).")]
    public Shader xraySilhouetteShader;

    private void Start()
    {
        // Ao iniciar, tenta achar o player imediatamente
        FindPlayer();
        
        // Garante a rotação correta para vista isométrica fixa (olhando para baixo)
        transform.rotation = Quaternion.Euler(basePitchAngle, 0f, 0f);

        // Garante o FOV original de 60° para manter ampla leitura tática do mapa
        Camera cam = GetComponent<Camera>();
        if (cam != null && !cam.orthographic)
        {
            cam.fieldOfView = 60f;
        }

        // Garante a presença do sistema de tremor de câmera (CameraShakeFeedback) desacoplado
        if (GetComponent<CameraShakeFeedback>() == null)
        {
            gameObject.AddComponent<CameraShakeFeedback>();
        }

        // Garante o sistema de Silhueta X-Ray atrás de paredes altas na dungeon (câmera 100% estável)
        if (enableXRaySilhouette)
        {
            XRaySilhouetteManager xray = GetComponent<XRaySilhouetteManager>();
            if (xray == null)
            {
                xray = gameObject.AddComponent<XRaySilhouetteManager>();
            }
            if (xraySilhouetteShader != null && xray.silhouetteShader == null)
            {
                xray.silhouetteShader = xraySilhouetteShader;
            }
        }
    }

    private void LateUpdate()
    {
        // Se por algum motivo perdemos o player (troca de cena/morte), procura de novo
        if (playerTransform == null)
        {
            FindPlayer();
        }

        // Se temos um player, seguimos ele mantendo o ângulo isométrico 100% estável
        if (playerTransform != null)
        {
            Vector3 desiredPosition = playerTransform.position + offset;
            transform.position = Vector3.Lerp(transform.position, desiredPosition, followSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(basePitchAngle, 0f, 0f);

            // Atualiza a posição do Player globalmente para os shaders de Dither Fade das paredes (Base)
            Vector3 pPos = playerTransform.position;
            Shader.SetGlobalVector("_PlayerPos", new Vector4(pPos.x, pPos.y + 1.0f, pPos.z, 1.0f));
        }
    }

    public void FindPlayer()
    {
        // Tenta achar pelo script de vida (funciona melhor que Tag as vezes)
        PlayerHealth playerScript = Object.FindFirstObjectByType<PlayerHealth>();

        if (playerScript != null)
        {
            playerTransform = playerScript.transform;
        }
        else
        {
            // Se falhar, tenta pela Tag tradicional
            GameObject taggedPlayer = GameObject.FindGameObjectWithTag("Player");
            if (taggedPlayer != null)
            {
                playerTransform = taggedPlayer.transform;
            }
        }
    }
}
