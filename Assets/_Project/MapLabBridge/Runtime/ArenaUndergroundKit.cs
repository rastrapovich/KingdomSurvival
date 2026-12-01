using System;
using System.Collections.Generic;
using UnityEngine;

namespace KingdomSurvival.MapLabBridge
{
    // Рисунки подземной арены (пакет KingdomSurvival_Location_Battle_Arenas_47PNG,
    // 01.12.2026), кроме объектов клеток (те — в Базе ассетов со слотами
    // «arena-object:<набор>.<вид>»): толща сверху, лента стен, срез ближнего
    // края, вставки в стену. Ассет — Resources/ArenaUnderground/ArenaUndergroundKit;
    // заполняет импорт «Kingdom Survival/Арена/Импорт подземных рисунков…».
    // Растры не в Git (в Git только .meta и этот ассет).
    [CreateAssetMenu(menuName = "Kingdom Survival/Арена/Подземный набор", fileName = "ArenaUndergroundKit")]
    public sealed class ArenaUndergroundKit : ScriptableObject
    {
        public const string ResourcesPath = "ArenaUnderground/ArenaUndergroundKit";

        public List<ArenaUndergroundSet> Sets = new List<ArenaUndergroundSet>();

        private static ArenaUndergroundKit cached;

        public static ArenaUndergroundKit Load()
        {
            if (cached == null)
                cached = Resources.Load<ArenaUndergroundKit>(ResourcesPath);
            return cached;
        }

        public ArenaUndergroundSet Find(string id)
        {
            foreach (ArenaUndergroundSet set in Sets)
                if (set != null && set.Id == id)
                    return set;
            return null;
        }
    }

    // Облик одной подземной темы (cave, lair, mine, ruin_cellar).
    [Serializable]
    public sealed class ArenaUndergroundSet
    {
        public string Id = string.Empty;
        // Толща сверху: бесшовные по XZ, 1024 px = 2 клетки.
        public List<Texture2D> RockTop = new List<Texture2D>();
        // Лента стены: бесшовная по горизонтали, 2048 × 768 = 4 × 1,5 клетки.
        public List<Texture2D> WallFace = new List<Texture2D>();
        // Срез ближнего края: 2048 × 256.
        public List<Texture2D> Rim = new List<Texture2D>();
        // Вставки в стену (проём хода, оклад крепи): 768 × 768.
        public List<Texture2D> Inserts = new List<Texture2D>();
        // Набор объектов клеток (слоты «arena-object:<ObjectSet>.<вид>»).
        public string ObjectSet = string.Empty;
        // Цвета пола (краска земли MapLab вместо травы): светлый, средний, тёмный, сухой.
        public Color FloorLight = new Color32(0xA8, 0x9A, 0x7C, 0xFF);
        public Color FloorMid = new Color32(0x96, 0x89, 0x6F, 0xFF);
        public Color FloorDark = new Color32(0x7A, 0x6E, 0x59, 0xFF);
        public Color FloorDry = new Color32(0xB2, 0xA3, 0x84, 0xFF);
        // Сумрак (множитель цвета вне света) и сила огня.
        public Color Ambient = new Color(0.58f, 0.55f, 0.53f, 1f);
        public float TorchStrength = 0.55f;
    }
}
