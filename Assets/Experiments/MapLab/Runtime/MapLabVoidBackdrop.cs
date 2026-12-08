using UnityEngine;

namespace KingdomSurvival.MapLab
{
    // v1.78, пакет 08: фон бездны — основная суша далеко внизу (LORE §17.0),
    // тучи, искры и дымка. Слои рисует шейдер бездны в экранных координатах
    // с параллаксом (MapLabView.Void). Бриф — ProjectDocs/VOID_LAND_BELOW_ART_BRIEF_RU.md.
    // Рисунки в Git не идут; ассет хранит ссылки на них.
    public sealed class MapLabVoidBackdrop : ScriptableObject
    {
        public const string Folder = "Assets/_Project/Art/MapLabVoid08";
        public const string AssetPath = Folder + "/MapLabVoidBackdrop.asset";

        [Tooltip("Земля внизу, вариант A (8192×4096, дуга лимба по верхней трети).")]
        public Texture2D LandA;
        [Tooltip("Земля внизу, вариант B.")]
        public Texture2D LandB;
        [Tooltip("Тучи без земли, повтор по горизонтали.")]
        public Texture2D Clouds;
        [Tooltip("Дальние искры, повтор по обеим осям.")]
        public Texture2D SparksFar;
        [Tooltip("Ближние искры, повтор по обеим осям.")]
        public Texture2D SparksNear;
        [Tooltip("Ближняя дымка, повтор по горизонтали.")]
        public Texture2D Haze;

        public Texture2D Land(int variant) => variant == 1 && LandB != null ? LandB : LandA != null ? LandA : LandB;

        public bool HasAny => LandA != null || LandB != null || Clouds != null || SparksFar != null || SparksNear != null || Haze != null;
    }
}
