using System;

// 06.12.2026 (встречи вплотную): куда встаёт герой у места на карте —
// вплотную перед входом его рисунка, а не в точке места. Точку знает рисунок
// карты (MapLabGameLive.FeatureApproach); ядро спрашивает её через Resolver,
// который ставит экран карты. Без рисунка — прежняя точка места.
public static class WorldMapPlaceApproach
{
    public static Func<LocationData, (bool Found, float X, float Y)> Resolver;

    // Цель приказа к месту — его точка входа, если приказ идёт в саму точку места.
    public static void Apply(LocationData location, ref float xPercent, ref float yPercent)
    {
        if (Resolver == null || location == null || location.IsWaypoint)
            return;
        if (Math.Abs(xPercent - location.MapXPercent) > 0.01f || Math.Abs(yPercent - location.MapYPercent) > 0.01f)
            return;
        (bool found, float x, float y) = Resolver(location);
        if (!found)
            return;
        xPercent = x;
        yPercent = y;
    }
}
