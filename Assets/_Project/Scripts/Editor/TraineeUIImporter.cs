using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Configura automaticamente os sprites do Desafio Trainee (Resources/TraineeUI):
/// Sprite 2D/UI, alpha transparente, sem mipmap e bordas 9-slice nos painéis/botões.
/// </summary>
public class TraineeUIImporter : AssetPostprocessor
{
    // Borda 9-slice em pixels (das imagens já recortadas/reduzidas).
    static readonly Dictionary<string, int> Borders = new Dictionary<string, int>
    {
        {"BotaoUniversal",44},{"VidaEscudoOrbs",65},{"Visualizador",266},{"BolsaSintetica",98},
        {"Infusoes",75},{"Bancada",241},{"BotaoPressed",46},{"BotaoDisabled",50},
        {"BotaoInfundindo",46},{"BotaoNormal",60},{"InventarioBancada",238},{"MesaTrabalho",253},
        {"CuraFundo",98},{"OpcaoCraft",28},{"AbaMesa",27},{"VisaoRobo",191},{"BotaoMenuHover",35},
        {"BotaoMenuNormal",35},{"AbaConfigHover",47},{"AbaConfig",47},{"TelaFundo",289},
    };

    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/TraineeUI/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.filterMode = FilterMode.Bilinear;
        ti.spritePixelsPerUnit = 100f;
        ti.maxTextureSize = 2048;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;

        string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        if (Borders.TryGetValue(name, out int b))
        {
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect; // necessário para 9-slice
            s.spriteBorder = new Vector4(b, b, b, b);
            ti.SetTextureSettings(s);
        }
    }
}
