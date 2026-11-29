using System;

// Редактор карты: случайный рельеф в выделенной области или на всей карте.
// Плавный шум (несколько октав) задаёт холмы и низины; область сходит к
// прежнему рельефу по мягкому краю. Результат одинаков при одном seed —
// «Другой вариант» меняет seed. Правит только высоты; тип клеток (холмы и
// горы) ставится сам по порогам высоты, как при кисти.
[Serializable]
public sealed class AuthoredRandomRelief
{
    public enum Blend
    {
        // Заменить высоты в области.
        Replace,
        // Прибавить к прежним (холмы поверх рельефа).
        Add,
        // Поднять, но не опускать (взять большее).
        Raise
    }

    public int Seed = 1;
    // Размер холмов, клеток (расстояние между вершинами).
    public float ScaleHexes = 8f;
    // Наибольшая высота холмов (0..1).
    public float Height = 0.6f;
    // Основание: высота низин (0..1).
    public float Base = 0f;
    // Неровность: доля мелких форм (0 — гладкие холмы, 1 — изрезанные).
    public float Roughness = 0.4f;
    // Резкость вершин: 1 — обычно, больше — острые пики и широкие долины.
    public float Sharpness = 1.3f;
    // Мягкий край области, клеток.
    public float EdgeHexes = 3f;
    public Blend Mode = Blend.Replace;
}

public static class AuthoredWorldMapRandomRelief
{
    // area — прямоугольник в пикселях полотна (x, y, ширина, высота); null —
    // вся карта. heights — исходные высоты (не меняются), результат — в data.
    public static int Apply(AuthoredWorldMapData data, float[] source, AuthoredRandomRelief p,
        double areaX, double areaY, double areaW, double areaH, bool wholeMap)
    {
        WorldMapHexGrid g = data.Grid;
        float[] h = data.Heights;
        int count = g.CellCount;
        double hex = g.HexWidth;
        double scale = Math.Max(1.0, p.ScaleHexes) * hex;
        double edge = Math.Max(0.0, p.EdgeHexes) * hex;
        float rough = Clamp01(p.Roughness);
        float sharp = Math.Max(0.3f, p.Sharpness);
        double x0 = wholeMap ? 0.0 : Math.Min(areaX, areaX + areaW), x1 = wholeMap ? g.CanvasWidth : Math.Max(areaX, areaX + areaW);
        double y0 = wholeMap ? 0.0 : Math.Min(areaY, areaY + areaH), y1 = wholeMap ? g.CanvasHeight : Math.Max(areaY, areaY + areaH);
        int changed = 0;
        for (int i = 0; i < count; i++)
        {
            g.CellCenter(g.CellAt(i), out double x, out double y);
            if (x < x0 || x > x1 || y < y0 || y > y1)
            {
                h[i] = source[i];
                continue;
            }
            // Вес мягкого края: 1 внутри, к границе области — 0. Край карты
            // при «вся карта» не смягчается.
            double inside = wholeMap ? double.MaxValue : Math.Min(Math.Min(x - x0, x1 - x), Math.Min(y - y0, y1 - y));
            float w = edge <= 1e-6 || wholeMap ? 1f : (float)Smooth(Math.Min(1.0, inside / edge));

            double n = Fbm(x / scale, y / scale, p.Seed, rough);
            float shaped = (float)Math.Pow(Clamp01((float)n), sharp);
            float value = Clamp01(p.Base) + shaped * Math.Max(0f, p.Height);
            float before = source[i];
            float target;
            switch (p.Mode)
            {
                case AuthoredRandomRelief.Blend.Add:
                    target = before + shaped * Math.Max(0f, p.Height);
                    break;
                case AuthoredRandomRelief.Blend.Raise:
                    target = Math.Max(before, value);
                    break;
                default:
                    target = value;
                    break;
            }
            float result = Clamp01(before + (target - before) * w);
            if (Math.Abs(result - before) > 1e-5f)
                changed++;
            h[i] = result;
        }
        return changed;
    }

    // Шум 0..1: три–пять октав value noise; неровность — вес мелких октав.
    private static double Fbm(double x, double y, int seed, float rough)
    {
        double sum = 0.0, norm = 0.0, amp = 1.0, freq = 1.0;
        int octaves = 4;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * Value(x * freq, y * freq, seed + o * 1013);
            norm += amp;
            amp *= 0.15 + 0.55 * rough;
            freq *= 2.03;
        }
        return sum / norm;
    }

    private static double Value(double x, double y, int seed)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi;
        double a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed);
        double c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
        double u = Smooth(fx), v = Smooth(fy);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    private static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xffffff) / (double)0x1000000;
        }
    }

    private static double Smooth(double t) => t * t * (3.0 - 2.0 * t);

    private static float Clamp01(float v) => float.IsNaN(v) ? 0f : Math.Max(0f, Math.Min(1f, v));
}
