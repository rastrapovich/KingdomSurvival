using System.Collections.Generic;
using UnityEngine;

namespace KingdomSurvival.UILayout
{
    /// <summary>
    /// Экран «Исследование места»: прямоугольник рисунка места внутри левой
    /// области. Режим, масштаб и смещение фона — из элемента <c>art</c>
    /// UI Конструктора; кружки этапов стоят в долях этого прямоугольника,
    /// поэтому при любой пропорции окна они остаются над своими участками.
    /// Обрезка учитывает точки: если при выбранном кадре видимый этап
    /// вышел бы за рамку, рисунок сдвигается, а при нехватке места —
    /// уменьшается, пока вход и все видимые точки не окажутся в рамке.
    /// Одна формула для игры и предпросмотра конструктора.
    /// </summary>
    public static class UILayoutExplorationArt
    {
        public const string NarratorFrameResource = "ExplorationUI/Skin/portrait_frame_9slice";
        public const float DialogueSkinReferenceHeight = 938f;
        public const float NarratorFrameOutset = 2f;
        public const int NarratorFrameSlice = 18;
        public static readonly Color NarratorFrameFallbackColor = new Color(0.52f, 0.44f, 0.32f);

        // Авторский кадр задаёт исходное приближение и точку фокуса.
        // Стиль рамки меняет режим вписывания, масштаб и положение уже выбранного кадра.
        public static Rect ApplyNarratorImageLayout(Rect crop, Vector2 sourceSize, Vector2 frameSize,
            UILayoutElementDefinition portrait, Vector2 reference, Vector2 actual)
        {
            if (portrait == null)
                return crop;

            Vector2 offset = UILayoutRuntimeApplier.ResolveImageOffset(portrait, reference, actual, Vector2.zero);
            if (portrait.ImageMode == UILayoutImageMode.Cover)
                return UILayoutRuntimeApplier.AdjustCoverCrop(crop, frameSize, portrait.ImageScale, offset);

            Vector2 sizeScale = Vector2.one * portrait.ImageScale;
            Vector2 cover = UILayoutRuntimeApplier.ResolveImageRect(sourceSize, frameSize,
                UILayoutImageMode.Cover, 1f, Vector2.zero).size;
            Vector2 fitted = UILayoutRuntimeApplier.ResolveImageRect(sourceSize, frameSize,
                portrait.ImageMode, 1f, Vector2.zero).size;
            if (cover.x > 0f && cover.y > 0f)
                sizeScale = Vector2.Scale(sizeScale, new Vector2(fitted.x / cover.x, fitted.y / cover.y));

            Vector2 center = frameSize * 0.5f;
            return new Rect(center + Vector2.Scale(crop.position - center, sizeScale) + offset,
                Vector2.Scale(crop.size, sizeScale));
        }

        public const string ScreenId = "location-exploration";
        public const string ArtElementId = "art";
        public const string NodeElementId = "node";
        public const string RouteElementId = "route";

        public static Rect Fit(
            Vector2 frameSize,
            float imageAspect,
            UILayoutImageMode mode,
            float scale,
            Vector2 offset,
            IReadOnlyList<Vector2> normalizedPoints,
            float nodeDiameter)
        {
            if (frameSize.x <= 0f || frameSize.y <= 0f)
                return Rect.zero;
            float aspect = imageAspect > 0f ? imageAspect : 1f;
            Rect rect = UILayoutRuntimeApplier.ResolveImageRect(new Vector2(aspect * 1000f, 1000f), frameSize, mode, scale, offset);
            if (normalizedPoints == null || normalizedPoints.Count == 0)
                return rect;

            float margin = Mathf.Max(0f, nodeDiameter) * 0.75f;
            for (int pass = 0; pass < 2; pass++)
            {
                Extent(rect, normalizedPoints, out float minX, out float maxX, out float minY, out float maxY);
                float needX = maxX - minX + margin * 2f;
                float needY = maxY - minY + margin * 2f;
                float shrink = Mathf.Min(1f, Mathf.Min(frameSize.x / Mathf.Max(1f, needX), frameSize.y / Mathf.Max(1f, needY)));
                if (shrink < 0.999f)
                {
                    Vector2 center = rect.center;
                    rect.size *= shrink;
                    rect.center = center;
                }
            }

            Extent(rect, normalizedPoints, out float x0, out float x1, out float y0, out float y1);
            rect.x += Shift(x0 - margin, x1 + margin, frameSize.x);
            rect.y += Shift(y0 - margin, y1 + margin, frameSize.y);
            return rect;
        }

        // Пиксельный центр точки в рамке.
        public static Vector2 PointIn(Rect imageRect, Vector2 normalized) =>
            new Vector2(imageRect.x + normalized.x * imageRect.width, imageRect.y + normalized.y * imageRect.height);

        // Масштаб рамки относительно опорного разрешения (по высоте).
        public static float ResolutionScale(Vector2 reference, Vector2 actual) =>
            reference.y > 0f && actual.y > 0f ? actual.y / reference.y : 1f;

        private static void Extent(Rect rect, IReadOnlyList<Vector2> points, out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = minY = float.MaxValue;
            maxX = maxY = float.MinValue;
            foreach (Vector2 point in points)
            {
                Vector2 p = PointIn(rect, point);
                minX = Mathf.Min(minX, p.x);
                maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y);
                maxY = Mathf.Max(maxY, p.y);
            }
        }

        private static float Shift(float min, float max, float size)
        {
            if (min < 0f)
                return -min;
            if (max > size)
                return size - max;
            return 0f;
        }
    }
}
