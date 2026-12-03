using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.OffScreenIndicator
{
    /// <summary>
    /// Utilitário matemático puro para projeção 3D -> Viewport 2D, tratamento de alvos atrás da câmera,
    /// cálculo do ponto de intersecção na borda do Canvas e ângulo direcional.
    /// </summary>
    public static class OffScreenIndicatorMath
    {
        /// <summary>
        /// Calcula se um alvo 3D está fora da tela e retorna sua posição ancorada na borda do Canvas e ângulo em graus.
        /// Retorna true quando o alvo está fora da tela (deve exibir marcador) e false quando está visível na tela.
        /// </summary>
        /// <param name="targetCamera">Câmera ativa usada para projetar o mundo.</param>
        /// <param name="worldPosition">Posição 3D do alvo no mundo.</param>
        /// <param name="canvasRect">RectTransform do Canvas onde os marcadores são posicionados.</param>
        /// <param name="edgeMarginPixels">Margem interna (em pixels de UI) em relação às bordas da tela.</param>
        /// <param name="anchoredPosition">Posição final em coordenadas locais do Canvas (ancorado no centro).</param>
        /// <param name="angleDegrees">Ângulo em graus para rotacionar um ícone que aponta originalmente para cima (+Y).</param>
        /// <param name="distanceToCamera">Distância euclidiana entre a câmera e o alvo.</param>
        public static bool TryComputeIndicator(
            Camera targetCamera,
            Vector3 worldPosition,
            RectTransform canvasRect,
            float edgeMarginPixels,
            out Vector2 anchoredPosition,
            out float angleDegrees,
            out float distanceToCamera)
        {
            anchoredPosition = Vector2.zero;
            angleDegrees = 0f;
            distanceToCamera = 0f;

            if (targetCamera == null || canvasRect == null)
            {
                return false;
            }

            distanceToCamera = Vector3.Distance(targetCamera.transform.position, worldPosition);
            Vector3 viewportPos = targetCamera.WorldToViewportPoint(worldPosition);

            // Verifica se o alvo está à frente da câmera e dentro dos limites visíveis [0, 1]
            bool isInFront = viewportPos.z > 0f;
            bool isInsideViewport = isInFront &&
                                    viewportPos.x >= 0f && viewportPos.x <= 1f &&
                                    viewportPos.y >= 0f && viewportPos.y <= 1f;

            if (isInsideViewport)
            {
                return false;
            }

            // Converte coordenadas normalizadas de viewport [0..1] para espaço centrado [-0.5..0.5]
            Vector2 centeredViewport = new Vector2(viewportPos.x - 0.5f, viewportPos.y - 0.5f);

            // Quando o alvo está atrás da câmera (z < 0), a projeção de perspectiva inverte os eixos X e Y;
            // invertemos o vetor de volta para que a seta aponte na direção real do perigo.
            if (!isInFront)
            {
                centeredViewport = -centeredViewport;
            }

            // Converte a direção para o espaço de pixels reais do Canvas
            Rect rect = canvasRect.rect;
            Vector2 pixelDirection = new Vector2(
                centeredViewport.x * rect.width,
                centeredViewport.y * rect.height);

            // Caso degenerado: alvo exatamente atrás do centro óptico da câmera
            if (pixelDirection.sqrMagnitude < 0.0001f)
            {
                pixelDirection = Vector2.down;
            }

            // Limites úteis da tela descontando a margem configurável nas 4 bordas
            float maxHalfWidth = Mathf.Max(10f, (rect.width * 0.5f) - edgeMarginPixels);
            float maxHalfHeight = Mathf.Max(10f, (rect.height * 0.5f) - edgeMarginPixels);

            // Calcula o fator de escala exato para projetar o vetor na intersecção mais próxima do retângulo da borda
            float scaleX = Mathf.Abs(pixelDirection.x) > 0.0001f ? maxHalfWidth / Mathf.Abs(pixelDirection.x) : float.MaxValue;
            float scaleY = Mathf.Abs(pixelDirection.y) > 0.0001f ? maxHalfHeight / Mathf.Abs(pixelDirection.y) : float.MaxValue;
            float borderScale = Mathf.Min(scaleX, scaleY);

            anchoredPosition = pixelDirection * borderScale;

            // Ângulo em graus assumindo que a arte da seta aponta para cima (+Y / 12 horas)
            angleDegrees = (Mathf.Atan2(pixelDirection.y, pixelDirection.x) * Mathf.Rad2Deg) - 90f;

            return true;
        }
    }
}
