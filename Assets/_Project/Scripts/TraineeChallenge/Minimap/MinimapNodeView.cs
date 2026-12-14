using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Representação visual de um módulo (sala ou corredor) no minimapa.
    /// Desenha o formato do piso amostrado como uma única máscara contínua (preenchimento + contorno) e aplica o código de cores / névoa de guerra.
    /// </summary>
    public class MinimapNodeView : MonoBehaviour
    {
        [Header("Paleta das Salas")]
        [Tooltip("Preenchimento das salas comuns visitadas, dos corredores e da sala inicial.")]
        public Color commonVisitedColor = new Color(0.42f, 0.36f, 0.56f, 0.92f);

        [Tooltip("Preenchimento da sala do Mercador visitada (vermelho).")]
        public Color merchantVisitedColor = new Color(0.86f, 0.20f, 0.24f, 0.96f);

        [Tooltip("Preenchimento da sala de Lore visitada (azul).")]
        public Color loreVisitedColor = new Color(0.18f, 0.54f, 0.94f, 0.96f);

        [Header("Névoa de Guerra (salas conhecidas, mas não visitadas)")]
        [Tooltip("Preenchimento escuro das salas conhecidas que ainda não foram exploradas.")]
        public Color fogUnvisitedFillColor = new Color(0.08f, 0.09f, 0.14f, 0.86f);

        [Tooltip("Cor do contorno, visível também sob a névoa de guerra.")]
        public Color outlineColor = new Color(0.55f, 0.72f, 0.92f, 0.65f);

        private MinimapRoomNode nodeData;
        private RawImage fillImage;
        private RawImage outlineImage;
        private Image poiIconImage;

        public MinimapRoomNode NodeData => nodeData;

        /// <summary>
        /// Monta os elementos visuais do nó dentro do container do mapa.
        /// </summary>
        /// <param name="outlineLayer">
        /// Camada opcional desenhada abaixo de todos os preenchimentos. Colocar os contornos nela mantém contínuas as junções entre sala e corredor,
        /// porque o preenchimento vizinho cobre o contorno na porta. Se for null, o contorno vira filho desta view.
        /// </param>
        public void Initialize(
            MinimapRoomNode node,
            float pixelsPerMeter,
            Sprite merchantIcon,
            Sprite loreIcon,
            Transform outlineLayer = null)
        {
            nodeData = node;
            if (node.floorGrid == null) return;

            Rect worldRect = MinimapFloorTextureBuilder.GetTextureWorldRectXZ(node.floorGrid);

            if (node.outlineMask != null)
            {
                outlineImage = CreateMaskImage(
                    $"{name}_Outline",
                    outlineLayer != null ? outlineLayer : transform,
                    node.outlineMask,
                    worldRect,
                    pixelsPerMeter);
            }

            if (node.fillMask != null)
            {
                fillImage = CreateMaskImage("Fill", transform, node.fillMask, worldRect, pixelsPerMeter);
            }

            if (node.roomType == MinimapRoomType.Merchant || node.roomType == MinimapRoomType.Lore)
            {
                CreatePoiIcon(node, pixelsPerMeter, node.roomType == MinimapRoomType.Merchant ? merchantIcon : loreIcon);
            }

            RefreshVisualState();
        }

        /// <summary>
        /// Atualiza a visibilidade, as cores da névoa de guerra e o ícone conforme o estado de descoberta.
        /// </summary>
        public void RefreshVisualState()
        {
            if (nodeData == null) return;

            bool showNode = nodeData.IsDiscovered || nodeData.IsVisited;
            if (gameObject.activeSelf != showNode) gameObject.SetActive(showNode);
            if (outlineImage != null && outlineImage.gameObject.activeSelf != showNode)
            {
                outlineImage.gameObject.SetActive(showNode);
            }

            if (!showNode) return;

            if (fillImage != null) fillImage.color = ResolveFillColor();
            if (outlineImage != null) outlineImage.color = outlineColor;

            if (poiIconImage != null)
            {
                // Livro some depois que a página da sala é coletada (a sala continua azul)
                bool hideIcon = nodeData.roomType == MinimapRoomType.Lore && nodeData.IsLoreCollected;
                if (poiIconImage.gameObject.activeSelf == hideIcon) poiIconImage.gameObject.SetActive(!hideIcon);

                poiIconImage.color = nodeData.IsVisited ? Color.white : new Color(1f, 1f, 1f, 0.72f);
            }
        }

        private void OnDestroy()
        {
            // O contorno pode estar em uma camada compartilhada, fora desta view.
            if (outlineImage != null && outlineImage.transform.parent != transform)
            {
                Destroy(outlineImage.gameObject);
            }
        }

        private static RawImage CreateMaskImage(
            string objectName,
            Transform parent,
            Texture2D mask,
            Rect worldRectXZ,
            float pixelsPerMeter)
        {
            GameObject obj = new GameObject(objectName);
            obj.transform.SetParent(parent, false);

            RectTransform rect = obj.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            // A máscara é criada em XZ do mundo, então não precisa de rotação: X do mundo -> X da UI, Z do mundo -> Y da UI.
            rect.anchoredPosition = worldRectXZ.center * pixelsPerMeter;
            rect.sizeDelta = worldRectXZ.size * pixelsPerMeter;

            RawImage image = obj.AddComponent<RawImage>();
            image.texture = mask;
            image.raycastTarget = false;
            return image;
        }

        private void CreatePoiIcon(MinimapRoomNode node, float pixelsPerMeter, Sprite sprite)
        {
            if (sprite == null) return;

            GameObject iconObj = new GameObject("RoomIcon");
            iconObj.transform.SetParent(transform, false);

            RectTransform iconRect = iconObj.AddComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = new Vector2(node.worldCenter.x, node.worldCenter.z) * pixelsPerMeter;
            iconRect.sizeDelta = new Vector2(26f, 26f);

            poiIconImage = iconObj.AddComponent<Image>();
            poiIconImage.sprite = sprite;
            poiIconImage.raycastTarget = false;
            poiIconImage.preserveAspect = true;
        }

        private Color ResolveFillColor()
        {
            if (!nodeData.IsVisited) return fogUnvisitedFillColor;

            switch (nodeData.roomType)
            {
                case MinimapRoomType.Merchant: return merchantVisitedColor;
                case MinimapRoomType.Lore:     return loreVisitedColor;
                default:                       return commonVisitedColor;
            }
        }
    }
}
