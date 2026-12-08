using System;

// 06.12.2026 (встречи вплотную): куда встаёт герой у места на карте —
// вплотную у его рисунка, а не в точке места. Точки знает рисунок карты
// (MapLabGameLive.FeatureRing); ядро спрашивает их через Resolver, который
// ставит экран карты. Без рисунка — прежняя точка места.
// 08.12.2026: к деревне, пещере и любому месту подходят с любой стороны —
// Resolver получает, откуда идёт отряд, и выбирает ближайшую по пути точку
// вокруг места, а не одну точку перед входом.
public static class WorldMapPlaceApproach
{
    // (место, откуда идёт отряд X, Y) → точка, где он встаёт.
    public static Func<LocationData, float, float, (bool Found, float X, float Y)> Resolver;

    // Цель приказа к месту — точка подхода с ближней стороны, если приказ идёт в саму точку места.
    public static void Apply(LocationData location, float fromXPercent, float fromYPercent, ref float xPercent, ref float yPercent)
    {
        if (Resolver == null || location == null || location.IsWaypoint)
            return;
        if (Math.Abs(xPercent - location.MapXPercent) > 0.01f || Math.Abs(yPercent - location.MapYPercent) > 0.01f)
            return;
        (bool found, float x, float y) = Resolver(location, fromXPercent, fromYPercent);
        if (!found)
            return;
        xPercent = x;
        yPercent = y;
    }
}
