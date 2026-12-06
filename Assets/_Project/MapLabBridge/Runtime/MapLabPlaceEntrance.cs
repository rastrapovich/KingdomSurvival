using KingdomSurvival.MapLab;
using UnityEngine;

namespace KingdomSurvival.MapLabBridge
{
    // 06.12.2026: точка входа рисунка места (дверь, устье, ворота) на земле.
    // Рисунок нарисован в ракурсе ArtPitch: точка на высоте h над опорой
    // рисунка лежит на земле на h / tan(ArtPitch) дальше от зрителя. Одна
    // формула для игры (куда идёт герой) и Редактора карты (где рисуется
    // маркер входа и куда должна прийти дорога).
    public static class MapLabPlaceEntrance
    {
        public const float ArtPitch = 50f;

        // Смещение точки входа от опоры по земле, ед. мира: x — вправо,
        // y — от зрителя (вглубь карты). Без заданного входа — опора.
        public static Vector2 GroundOffset(MapLabArtEntry entry, float width, float height)
        {
            if (entry == null || !entry.HasEntrance)
                return Vector2.zero;
            float dx = (entry.Entrance.x - entry.Pivot.x) * width;
            float h = (entry.Entrance.y - entry.Pivot.y) * height;
            return new Vector2(dx, h / Mathf.Tan(ArtPitch * Mathf.Deg2Rad));
        }

        // Где встаёт герой: вплотную перед входом, снаружи препятствия рисунка
        // (оно — как в MapLabGameLive.Obstacles: полуширина 0,28 ширины,
        // полуглубина 0,6 от неё).
        public static Vector2 StandOffset(MapLabArtEntry entry, float width, float height)
        {
            float half = Mathf.Clamp(width * 0.28f, 0.25f, 3f);
            float halfDepth = half * 0.6f;
            if (entry == null || !entry.HasEntrance)
                return new Vector2(0f, -(halfDepth + 0.6f));
            Vector2 door = GroundOffset(entry, width, height);
            bool infront = Mathf.Abs(door.x) <= half + 0.3f;
            float depth = infront ? Mathf.Min(door.y, -halfDepth) - 0.5f : door.y - 0.5f;
            return new Vector2(door.x, depth);
        }
    }
}
