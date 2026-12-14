using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Converte um <see cref="MinimapFloorGrid"/> em texturas brancas de máscara alfa (preenchimento e contorno)
    /// que o minimapa colore em runtime. Um texel = uma célula da grade, mais uma borda transparente de uma célula
    /// para o anel de contorno caber dentro da textura.
    /// </summary>
    public static class MinimapFloorTextureBuilder
    {
        public const int BorderCells = 1;

        public static Texture2D BuildFillTexture(MinimapFloorGrid grid)
        {
            return BuildMask(grid, (x, z) => grid.IsFilled(x, z));
        }

        /// <summary>
        /// Contorno = células vazias encostadas em uma célula caminhável (8 vizinhas), desenhado por fora do formato do piso.
        /// </summary>
        public static Texture2D BuildOutlineTexture(MinimapFloorGrid grid)
        {
            return BuildMask(grid, (x, z) =>
            {
                if (grid.IsFilled(x, z)) return false;
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (grid.IsFilled(x + dx, z + dz)) return true;
                    }
                }
                return false;
            });
        }

        /// <summary>
        /// Retângulo XZ no mundo coberto pelas texturas geradas (grade + borda).
        /// </summary>
        public static Rect GetTextureWorldRectXZ(MinimapFloorGrid grid)
        {
            float border = BorderCells * grid.cellSize;
            Rect inner = grid.WorldRectXZ;
            return new Rect(
                inner.xMin - border,
                inner.yMin - border,
                inner.width + border * 2f,
                inner.height + border * 2f);
        }

        private static Texture2D BuildMask(MinimapFloorGrid grid, System.Func<int, int, bool> isOpaque)
        {
            int texWidth = grid.width + BorderCells * 2;
            int texHeight = grid.height + BorderCells * 2;

            Texture2D texture = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false)
            {
                name = "MinimapFloorMask",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };

            Color32 opaque = new Color32(255, 255, 255, 255);
            Color32 clear = new Color32(255, 255, 255, 0);
            Color32[] pixels = new Color32[texWidth * texHeight];

            // A linha 0 da textura é a de baixo, o que corresponde a -Z no mundo -> -Y na UI.
            for (int ty = 0; ty < texHeight; ty++)
            {
                for (int tx = 0; tx < texWidth; tx++)
                {
                    int gx = tx - BorderCells;
                    int gz = ty - BorderCells;
                    pixels[ty * texWidth + tx] = isOpaque(gx, gz) ? opaque : clear;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
