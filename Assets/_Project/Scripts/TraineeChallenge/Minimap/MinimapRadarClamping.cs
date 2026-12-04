using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Utilitário matemático puro para calcular o Radar Clamping de pontos de interesse
    /// na borda do visor do minimapa quando estão fora da área visível.
    /// </summary>
    public static class MinimapRadarClamping
    {
        /// <summary>
        /// Calcula a posição de um ponto de interesse dentro do visor do minimapa.
        /// Se o ponto estiver fora do retângulo visível, fixa (clamp) a posição na borda interna
        /// e calcula o ângulo direcional apontando para o destino.
        /// </summary>
        /// <param name="relativeMapOffset">Posição do alvo em pixels relativa ao centro do visor do minimapa.</param>
        /// <param name="viewportHalfSize">Metade da largura e altura útil do visor (já descontada a margem).</param>
        /// <param name="clampedPosition">Posição final em coordenadas locais do visor.</param>
        /// <param name="directionAngleDeg">Ângulo em graus apontando para o alvo (0° = cima/+Y).</param>
        /// <returns>True se o alvo precisou ser preso na borda (está fora do visor); False se está dentro do visor.</returns>
        public static bool TryClampToViewportBorder(
            Vector2 relativeMapOffset,
            Vector2 viewportHalfSize,
            out Vector2 clampedPosition,
            out float directionAngleDeg)
        {
            float safeHalfW = Mathf.Max(8f, viewportHalfSize.x);
            float safeHalfH = Mathf.Max(8f, viewportHalfSize.y);

            bool isInside = Mathf.Abs(relativeMapOffset.x) <= safeHalfW &&
                            Mathf.Abs(relativeMapOffset.y) <= safeHalfH;

            if (isInside)
            {
                clampedPosition = relativeMapOffset;
                directionAngleDeg = 0f;
                return false;
            }

            // Calcula o fator de escala exato até a interseção mais próxima do retângulo do visor
            float scaleX = Mathf.Abs(relativeMapOffset.x) > 0.0001f ? safeHalfW / Mathf.Abs(relativeMapOffset.x) : float.MaxValue;
            float scaleY = Mathf.Abs(relativeMapOffset.y) > 0.0001f ? safeHalfH / Mathf.Abs(relativeMapOffset.y) : float.MaxValue;
            float borderScale = Mathf.Min(scaleX, scaleY);

            clampedPosition = relativeMapOffset * borderScale;
            directionAngleDeg = (Mathf.Atan2(relativeMapOffset.y, relativeMapOffset.x) * Mathf.Rad2Deg) - 90f;

            return true;
        }
    }
}
