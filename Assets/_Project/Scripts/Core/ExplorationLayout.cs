using System;
using System.Collections.Generic;

// Случайная раскладка точек исследования (правки пользователя 30.11.2026):
// вход — у правого края рисунка, ближе к окну диалога; остальные точки
// растут деревом короткими шагами вверх и влево, не налезая друг на друга
// и не пересекая чужие линии. Шаг — как в ручной расстановке шахты
// (0,09–0,13 высоты рисунка). Чистая функция: одно зерно — одна раскладка.
public sealed class ExplorationLayoutPoint
{
    public string Id = string.Empty;
    public float X;
    public float Y;
    public string ParentId = string.Empty;
}

public static class ExplorationLayout
{
    public const float MinStep = 0.09f;
    public const float MaxStep = 0.13f;
    public const float MinGap = 0.075f;
    public const int MaxChildren = 3;

    // nodes: точки по порядку; ParentId — обязательный родитель (уже в списке
    // выше) или пусто — партия выбирает сама.
    public static List<ExplorationLayoutPoint> Generate(int seed, float aspect, string entryId, IList<(string Id, string ParentId)> nodes)
    {
        aspect = aspect > 0.1f ? aspect : 1.5f;
        Random random = new Random(seed);
        List<ExplorationLayoutPoint> placed = new List<ExplorationLayoutPoint>();
        Dictionary<string, int> children = new Dictionary<string, int>();

        placed.Add(new ExplorationLayoutPoint
        {
            Id = entryId,
            X = 0.80f + (float)random.NextDouble() * 0.07f,
            Y = 0.80f + (float)random.NextDouble() * 0.07f
        });
        children[entryId] = 0;

        foreach ((string id, string forcedParent) in nodes)
        {
            ExplorationLayoutPoint parent = !string.IsNullOrEmpty(forcedParent) ? placed.Find(p => p.Id == forcedParent) : null;
            if (parent == null)
                parent = PickParent(random, placed, children);
            ExplorationLayoutPoint point = Place(random, aspect, placed, parent);
            point.Id = id;
            point.ParentId = parent.Id;
            placed.Add(point);
            children[id] = 0;
            children[parent.Id] = children.TryGetValue(parent.Id, out int count) ? count + 1 : 1;
        }
        return placed;
    }

    private static ExplorationLayoutPoint PickParent(Random random, List<ExplorationLayoutPoint> placed, Dictionary<string, int> children)
    {
        List<ExplorationLayoutPoint> open = placed.FindAll(p => children[p.Id] < MaxChildren);
        if (open.Count == 0)
            open = placed;
        // Чаще продолжаем недавние ветки: схема ветвится, а не звездой у входа.
        if (open.Count > 1 && random.NextDouble() < 0.65)
        {
            int recent = Math.Min(4, open.Count);
            return open[open.Count - 1 - random.Next(recent)];
        }
        return open[random.Next(open.Count)];
    }

    private static ExplorationLayoutPoint Place(Random random, float aspect, List<ExplorationLayoutPoint> placed, ExplorationLayoutPoint parent)
    {
        ExplorationLayoutPoint best = null;
        float bestScore = float.MinValue;
        for (int attempt = 0; attempt < 160; attempt++)
        {
            bool relaxed = attempt >= 70;
            double angle = relaxed ? random.NextDouble() * Math.PI * 2.0 : (70.0 + random.NextDouble() * 145.0) * Math.PI / 180.0;
            double step = (relaxed ? MinStep : MinStep) + random.NextDouble() * ((relaxed ? 0.18f : MaxStep) - MinStep);
            // Работаем в единицах высоты рисунка: x растянут пропорцией.
            float u = parent.X * aspect + (float)(Math.Cos(angle) * step);
            float v = parent.Y - (float)(Math.Sin(angle) * step);
            float x = u / aspect;
            if (x < 0.04f || x > 0.93f || v < 0.07f || v > 0.93f)
                continue;
            float gap = MinDistance(aspect, placed, x, v);
            bool clear = gap >= MinGap && ClearOfLines(aspect, placed, parent, x, v);
            if (clear && !relaxed)
                return new ExplorationLayoutPoint { X = x, Y = v };
            float score = gap + (clear ? 1f : 0f);
            if (score > bestScore)
            {
                bestScore = score;
                best = new ExplorationLayoutPoint { X = x, Y = v };
            }
            if (clear)
                return best;
        }
        return best ?? new ExplorationLayoutPoint { X = Math.Max(0.05f, parent.X - 0.06f), Y = Math.Max(0.08f, parent.Y - 0.08f) };
    }

    private static float MinDistance(float aspect, List<ExplorationLayoutPoint> placed, float x, float y)
    {
        float min = float.MaxValue;
        foreach (ExplorationLayoutPoint point in placed)
            min = Math.Min(min, Distance(aspect, point.X, point.Y, x, y));
        return min;
    }

    public static float Distance(float aspect, float x1, float y1, float x2, float y2)
    {
        float dx = (x1 - x2) * aspect;
        float dy = y1 - y2;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    // Новая линия parent→(x,y) не проходит рядом с чужими точками и не
    // пересекает уже проведённые линии; новая точка не лежит на чужой линии.
    private static bool ClearOfLines(float aspect, List<ExplorationLayoutPoint> placed, ExplorationLayoutPoint parent, float x, float y)
    {
        foreach (ExplorationLayoutPoint point in placed)
        {
            if (point != parent && SegmentDistance(aspect, point.X, point.Y, parent.X, parent.Y, x, y) < 0.045f)
                return false;
        }
        foreach (ExplorationLayoutPoint point in placed)
        {
            ExplorationLayoutPoint from = string.IsNullOrEmpty(point.ParentId) ? null : placed.Find(p => p.Id == point.ParentId);
            if (from == null)
                continue;
            if (SegmentDistance(aspect, x, y, from.X, from.Y, point.X, point.Y) < 0.04f)
                return false;
            if (from == parent || point == parent)
                continue;
            if (Intersects(aspect, parent.X, parent.Y, x, y, from.X, from.Y, point.X, point.Y))
                return false;
        }
        return true;
    }

    private static float SegmentDistance(float aspect, float px, float py, float ax, float ay, float bx, float by)
    {
        float pu = px * aspect, au = ax * aspect, bu = bx * aspect;
        float dx = bu - au, dy = by - ay;
        float length = dx * dx + dy * dy;
        float t = length < 1e-6f ? 0f : Math.Max(0f, Math.Min(1f, ((pu - au) * dx + (py - ay) * dy) / length));
        float cx = au + t * dx - pu, cy = ay + t * dy - py;
        return (float)Math.Sqrt(cx * cx + cy * cy);
    }

    private static bool Intersects(float aspect, float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy)
    {
        float Cross(float ox, float oy, float px, float py, float qx, float qy) => (px - ox) * (qy - oy) - (py - oy) * (qx - ox);
        ax *= aspect; bx *= aspect; cx *= aspect; dx *= aspect;
        float d1 = Cross(cx, cy, dx, dy, ax, ay);
        float d2 = Cross(cx, cy, dx, dy, bx, by);
        float d3 = Cross(ax, ay, bx, by, cx, cy);
        float d4 = Cross(ax, ay, bx, by, dx, dy);
        return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
    }
}
