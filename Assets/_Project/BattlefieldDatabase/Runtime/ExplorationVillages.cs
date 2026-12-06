using System;
using System.Collections.Generic;
using UnityEngine;

namespace KingdomSurvival.BattlefieldDatabase
{
    // 06.12.2026: «Деревня» — вид места в «Исследовании места»: фон, точки и
    // жители деревни правятся здесь. Дела точек (торговля, корчма, доска…) —
    // действия профиля Базы поселений по ID: торговцы, цены, корчма и доска
    // остаются там. Сюжетная деревня — своя запись (места карты или профиль);
    // безымянные деревни — общий шаблон. Жители — только авторские.
    [Serializable]
    public sealed class ExplorationVillageResident
    {
        public string Id = string.Empty;
        public string Name = "Житель";
        public string Role = string.Empty;
        public Texture2D Portrait;
        // Точка на рисунке, у которой стоит житель; пусто — только в окне.
        public string PointId = string.Empty;
        // Разговор Базы диалогов; пусто — приветствие.
        public string DialogueId = string.Empty;
        // Торговец профиля Базы поселений; пусто — не торгует.
        public string MerchantId = string.Empty;
        // Запасная реплика, если разговора нет.
        [TextArea(2, 5)] public string Greeting = string.Empty;
    }

    [Serializable]
    public sealed class ExplorationVillagePoint
    {
        public string Id = string.Empty;
        public string Title = "Точка";
        // Доли рисунка: x слева направо, y сверху вниз.
        public Vector2 Position = new Vector2(0.5f, 0.6f);
        // Действие профиля Базы поселений (торговля, корчма, доска…); пусто —
        // точка жителя или просто место.
        public string ActionId = string.Empty;
    }

    [Serializable]
    public sealed class ExplorationVillageEntry
    {
        public string Id = string.Empty;
        public string DisplayName = "Новая деревня";
        // Общий шаблон безымянных деревень (одна запись-шаблон на базу).
        public bool Template;
        // Профили Базы поселений и места карты, для которых действует запись.
        public List<string> SettlementProfileIds = new List<string>();
        public List<string> WorldLocationIds = new List<string>();
        public Texture2D Background;
        public List<ExplorationVillagePoint> Points = new List<ExplorationVillagePoint>();
        public List<ExplorationVillageResident> Residents = new List<ExplorationVillageResident>();

        public ExplorationVillagePoint FindPoint(string id) =>
            string.IsNullOrEmpty(id) ? null : Points?.Find(p => p != null && p.Id == id);

        public ExplorationVillageResident FindResident(string id) =>
            string.IsNullOrEmpty(id) ? null : Residents?.Find(r => r != null && r.Id == id);
    }

    public static class ExplorationVillages
    {
        // Запись для деревни: место карты → профиль → шаблон (только для
        // профиля деревни, у которого своей записи нет).
        public static ExplorationVillageEntry For(ExplorationDatabaseAsset database, string locationId, string profileId, bool useTemplate)
        {
            List<ExplorationVillageEntry> villages = database?.villages;
            if (villages == null)
                return null;
            if (!string.IsNullOrEmpty(locationId))
            {
                ExplorationVillageEntry byLocation = villages.Find(v => v != null && v.WorldLocationIds != null && v.WorldLocationIds.Contains(locationId));
                if (byLocation != null)
                    return byLocation;
            }
            if (!string.IsNullOrEmpty(profileId))
            {
                ExplorationVillageEntry byProfile = villages.Find(v => v != null && !v.Template && v.SettlementProfileIds != null && v.SettlementProfileIds.Contains(profileId));
                if (byProfile != null)
                    return byProfile;
            }
            return useTemplate ? villages.Find(v => v != null && v.Template) : null;
        }
    }
}
