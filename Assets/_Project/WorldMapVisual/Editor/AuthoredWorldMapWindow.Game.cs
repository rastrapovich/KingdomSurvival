using KingdomSurvival.MapLab;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // 12Ф-7: слой «Время пути» и панель «⚙ Игра» Редактора карты: общие
    // настройки игры (время и движение, облака тумана, население и угрозы) —
    // та же секция, что в «Генераторе карты»; облик карты (палитра, мазки,
    // тушь) настраивается в «Генераторе карты» на варианте «Карта автора».
    public sealed partial class AuthoredWorldMapWindow
    {
        private bool showTravel;
        private bool showGameSettings;
        private double[] travelHours;
        private double travelMax;

        private double[] TravelHours
        {
            get
            {
                if (travelHours == null || travelHours.Length != Data.CellCount)
                {
                    WorldMapVisualRuntime.ApplyMovementRules();
                    travelHours = AuthoredWorldMapTravel.HoursFromStart(Data, Layout, WorldMapMovementRules.Current);
                    travelMax = AuthoredWorldMapTravel.MaxFinite(travelHours);
                }
                return travelHours;
            }
        }

        private Color TintTravel(Color color, int cell)
        {
            if (!showTravel)
                return color;
            double h = TravelHours[cell];
            if (double.IsInfinity(h))
                return Color.Lerp(color, new Color(0.15f, 0.15f, 0.15f), 0.7f);
            float t = travelMax > 0.0 ? Mathf.Clamp01((float)(h / travelMax)) : 0f;
            // Зелёный — близко, жёлтый, красный — далеко; полосы каждые 6 ч.
            Color heat = t < 0.5f ? Color.Lerp(new Color(0.2f, 0.75f, 0.3f), new Color(0.95f, 0.85f, 0.2f), t * 2f)
                : Color.Lerp(new Color(0.95f, 0.85f, 0.2f), new Color(0.85f, 0.2f, 0.15f), (t - 0.5f) * 2f);
            bool band = ((int)(h / 6.0) & 1) == 1;
            Color mixed = Color.Lerp(color, heat, band ? 0.62f : 0.5f);
            mixed.a = 1f;
            return mixed;
        }

        private string TravelLabel(int cell)
        {
            if (!showTravel || cell < 0 || cell >= Data.CellCount)
                return string.Empty;
            double h = TravelHours[cell];
            return double.IsInfinity(h) ? "   не дойти" : $"   {h:0.#} ч от лагеря (самое дальнее — {travelMax:0} ч)";
        }

        private void DrawGameSettings()
        {
            Header("Проверка карты");
            EditorGUI.BeginChangeCheck();
            float far = EditorGUILayout.Slider(new GUIContent("Место далеко, ч", "Предупреждать, если до места дальше этого от лагеря и деревень"), Data.FarPlaceHours, 4f, 96f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(asset, "Редактор карты: проверка");
                Data.FarPlaceHours = far;
                MarkChanged(true);
            }

            Header("Облик карты");
            EditorGUILayout.HelpBox("Палитра, мазки, тушь, тени, ассеты и облака — в «Генераторе карты». Выберите там «Тип региона» → «Карта автора» и «Сгенерировать предпросмотр»: облик настраивается на этой карте. Затем «Применить облик к игре».", MessageType.None);
            if (GUILayout.Button("Открыть «Генератор карты»"))
            {
                Save();
                EditorApplication.ExecuteMenuItem("Kingdom Survival/Генератор карты");
            }

            Header("Общие настройки игры");
            if (MapLabPlanSource.DrawGameSettings != null)
            {
                EditorGUI.BeginChangeCheck();
                MapLabPlanSource.DrawGameSettings();
                if (EditorGUI.EndChangeCheck())
                {
                    travelHours = null;
                    textureDirty = true;
                }
            }
            else
                EditorGUILayout.HelpBox("Секция настроек игры не загружена (модуль MapLabBridge).", MessageType.Warning);
        }
    }
}
