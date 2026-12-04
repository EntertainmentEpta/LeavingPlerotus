using UnityEngine;
using UnityEngine.UI;

namespace LeavingPlerotus.TraineeChallenge.Minimap
{
    /// <summary>
    /// Visual representation of one module (room or corridor) on the minimap.
    /// Draws the sampled floor shape as a single continuous mask (fill + outline) and applies the color code / fog of war.
    /// </summary>
    public class MinimapNodeView : MonoBehaviour
    {
        [Header("Room Palette")]
        [Tooltip("Fill of visited common rooms, corridors and the start room.")]
        public Color commonVisitedColor = new Color(0.42f, 0.36f, 0.56f, 0.92f);

        [Tooltip("Fill of the visited Merchant room (red).")]
        public Color merchantVisitedColor = new Color(0.86f, 0.20f, 0.24f, 0.96f);

        [Tooltip("Fill of the visited Lore room (blue).")]
        public Color loreVisitedColor = new Color(0.18f, 0.54f, 0.94f, 0.96f);

        [Header("Fog of War (known but unvisited rooms)")]
        [Tooltip("Dark fill for rooms that are known but not explored yet.")]
        public Color fogUnvisitedFillColor = new Color(0.08f, 0.09f, 0.14f, 0.86f);

        [Tooltip("Outline color, visible in fog of war as well.")]
        public Color outlineColor = new Color(0.55f, 0.72f, 0.92f, 0.65f);

        private MinimapRoomNode nodeData;
        private RawImage fillImage;
        private RawImage outlineImage;
        private Image poiIconImage;

        public MinimapRoomNode NodeData => nodeData;

        /// <summary>
        /// Builds the visuals of the node inside the map content container.
        /// </summary>
        /// <param name="outlineLayer">
        /// Optional layer rendered below every fill. Placing outlines there keeps room/corridor joints seamless,
        /// because the neighbor fill covers the outline at the doorway. When null the outline is a child of this view.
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
        /// Updates visibility, fog-of-war colors and icon according to discovery state.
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
                poiIconImage.color = nodeData.IsVisited ? Color.white : new Color(1f, 1f, 1f, 0.72f);
            }
        }

        private void OnDestroy()
        {
            // The outline may live in a shared layer outside this view.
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
            // Mask is authored in world XZ, so no rotation is needed: world X -> UI X, world Z -> UI Y.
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
            iconRect.sizeDelta = new Vector2(22f, 22f);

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
