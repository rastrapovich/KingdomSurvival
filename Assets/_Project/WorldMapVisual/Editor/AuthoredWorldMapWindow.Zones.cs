using System.Collections.Generic;
using KingdomSurvival.Encounters;
using KingdomSurvival.SettlementDatabase;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // 12Ф-4: зоны (лес с опушкой, пашня, приречье …) и профиль деревни.
    public sealed partial class AuthoredWorldMapWindow
    {
        private enum ZoneBrush
        {
            Paint,
            Fill,
            Erase
        }

        private static readonly string[] ZoneBrushTitles = { "Кисть", "Заливка", "Ластик" };

        private ZoneBrush zoneBrush;
        private int selectedZone = -1;
        private bool zoneSetsTerrain = true;
        private bool showZonesAlways;
        private int newZoneKind;
        private string[] poolIds;
        private string[] poolTitles;
        private string[] profileIds;
        private string[] profileTitles;

        private bool ShowZones => tool == Tool.Zones || showZonesAlways;

        // ---------------- Инспектор зон ----------------

        private void DrawZonesInspector()
        {
            Header("Новая зона");
            string[] kindTitles = new string[AuthoredWorldMapZones.Kinds.Length];
            for (int k = 0; k < kindTitles.Length; k++)
                kindTitles[k] = AuthoredWorldMapZones.KindTitle(AuthoredWorldMapZones.Kinds[k]);
            EditorGUILayout.BeginHorizontal();
            newZoneKind = EditorGUILayout.Popup(newZoneKind, kindTitles);
            if (GUILayout.Button("+ Создать", GUILayout.Width(80f)))
                CreateZone();
            EditorGUILayout.EndHorizontal();

            Header("Кисть");
            zoneBrush = (ZoneBrush)GUILayout.Toolbar((int)zoneBrush, ZoneBrushTitles);
            if (zoneBrush != ZoneBrush.Fill)
                brushRadius = EditorGUILayout.Slider(new GUIContent("Размер, клеток", "[ и ] — меньше/больше"), brushRadius, 0.5f, 20f);
            zoneSetsTerrain = EditorGUILayout.Toggle(new GUIContent("Ставить тип клеток", "Лес и опушка ставят «Лес», пашня — «Поле». Выключено — только зона."), zoneSetsTerrain);
            EditorGUI.BeginChangeCheck();
            showZonesAlways = EditorGUILayout.Toggle(new GUIContent("Зоны в других инструментах", "Подкраска зон видна всегда"), showZonesAlways);
            if (EditorGUI.EndChangeCheck())
                textureDirty = true;

            Header("Зоны: " + Data.Zones.Count);
            for (int i = 0; i < Data.Zones.Count; i++)
            {
                Color previous = GUI.backgroundColor;
                GUI.backgroundColor = ZoneColor(i);
                if (GUILayout.Toggle(selectedZone == i, AuthoredWorldMapZones.DisplayName(Data, i), "Button") && selectedZone != i)
                {
                    selectedZone = i;
                    textureDirty = true;
                }
                GUI.backgroundColor = previous;
            }
            if (selectedZone < 0 || selectedZone >= Data.Zones.Count)
            {
                EditorGUILayout.HelpBox("Выберите или создайте зону. Клик кистью без выбранной зоны создаёт новую зону выбранного вида.", MessageType.None);
                return;
            }

            AuthoredZone zone = Data.Zones[selectedZone];
            Header("Выбранная зона");
            EnsurePools();
            int kindIndex = System.Array.IndexOf(AuthoredWorldMapZones.Kinds, zone.Kind);
            int poolIndex = System.Array.IndexOf(poolIds, zone.EncounterPoolId ?? string.Empty);
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.TextField("Название", zone.Name);
            kindIndex = EditorGUILayout.Popup("Вид", Mathf.Max(0, kindIndex), kindTitles);
            poolIndex = EditorGUILayout.Popup(new GUIContent("Встречи в дороге", "Пул Базы встреч, когда отряд в этой зоне"), Mathf.Max(0, poolIndex), poolTitles);
            float density = zone.ForestDensity, edge = zone.ForestEdgeHexes, clearings = zone.Clearings;
            if (AuthoredWorldMapZones.IsForest(AuthoredWorldMapZones.Kinds[kindIndex]))
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Редколесье", GUILayout.Width(70f));
                density = GUILayout.HorizontalSlider(density, 0f, 1f);
                EditorGUILayout.LabelField("Сплошной", GUILayout.Width(58f));
                EditorGUILayout.EndHorizontal();
                edge = EditorGUILayout.Slider(new GUIContent("Опушка, клеток", "На сколько клеток от края лес редеет"), edge, 0f, 5f);
                clearings = EditorGUILayout.Slider(new GUIContent("Поляны"), clearings, 0f, 1f);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(asset, "Редактор карты: зона");
                zone.Name = name;
                zone.Kind = AuthoredWorldMapZones.Kinds[kindIndex];
                zone.EncounterPoolId = poolIndex > 0 ? poolIds[poolIndex] : string.Empty;
                zone.ForestDensity = density;
                zone.ForestEdgeHexes = edge;
                zone.Clearings = clearings;
                MarkChanged(true);
            }
            EditorGUILayout.LabelField("Клеток: " + AuthoredWorldMapZones.CellCount(Data, selectedZone), EditorStyles.miniLabel);
            EditorGUILayout.HelpBox("В дороге по зоне встречи берутся из её пула (если выбран), а встречи с условием «zone:" + zone.Kind + "» могут выпасть только здесь. Название — для себя и историй; новые факты мира — сначала в LORE.", MessageType.None);
            if (GUILayout.Button("Удалить зону"))
            {
                Undo.RecordObject(asset, "Редактор карты: удалить зону");
                AuthoredWorldMapZones.Delete(Data, selectedZone);
                selectedZone = -1;
                MarkChanged(true);
            }
        }

        private void CreateZone()
        {
            Undo.RecordObject(asset, "Редактор карты: новая зона");
            if (AuthoredWorldMapZones.Add(Data, AuthoredWorldMapZones.Kinds[newZoneKind]) == null)
            {
                ShowNotification(new GUIContent("Зон не больше 250"), 1.5);
                return;
            }
            selectedZone = Data.Zones.Count - 1;
            MarkChanged(true);
        }

        private void EnsurePools()
        {
            if (poolIds != null)
                return;
            List<string> ids = new List<string> { string.Empty };
            List<string> titles = new List<string> { "— обычные встречи —" };
            EncounterDatabaseAsset database = Resources.Load<EncounterDatabaseAsset>(EncounterDatabaseAsset.ResourcesPath);
            if (database != null)
                foreach (EncounterPoolDefinition pool in database.Pools)
                    if (pool != null && !string.IsNullOrEmpty(pool.PoolId))
                    {
                        ids.Add(pool.PoolId);
                        titles.Add(string.IsNullOrWhiteSpace(pool.DisplayName) ? pool.PoolId : pool.DisplayName + " (" + pool.PoolId + ")");
                    }
            poolIds = ids.ToArray();
            poolTitles = titles.ToArray();
        }

        // ---------------- Кисть зон ----------------

        private void ZonePointerDown(double px, double py, int index)
        {
            if (zoneBrush != ZoneBrush.Erase && (selectedZone < 0 || selectedZone >= Data.Zones.Count))
                CreateZone();
            if (zoneBrush != ZoneBrush.Erase && selectedZone < 0)
                return;
            if (zoneBrush == ZoneBrush.Fill)
            {
                Undo.RecordObject(asset, "Редактор карты: заливка зоны");
                AuthoredWorldMapZones.Fill(Data, selectedZone, index);
                MarkChanged(true);
                dragging = false;
                return;
            }
            ZonePointerDrag(px, py);
        }

        private void ZonePointerDrag(double px, double py)
        {
            if (zoneBrush == ZoneBrush.Fill)
                return;
            Undo.RecordObject(asset, "Редактор карты: зона");
            AuthoredWorldMapZones.Paint(Data, zoneBrush == ZoneBrush.Erase ? -1 : selectedZone, px, py, brushRadius, zoneSetsTerrain);
            MarkChanged(true);
        }

        // ---------------- Подкраска схемы ----------------

        private static Color ZoneColor(int index)
        {
            float hue = (index * 0.61803f + 0.08f) % 1f;
            return Color.HSVToRGB(hue, 0.55f, 0.95f);
        }

        private Color TintZone(Color color, int cell)
        {
            if (!ShowZones)
                return color;
            byte[] zones = Data.ZoneMap;
            int z = cell < zones.Length ? zones[cell] - 1 : -1;
            if (z < 0 || z >= Data.Zones.Count)
                return color;
            Color tint = ZoneColor(z);
            Color mixed = Color.Lerp(color, tint, z == selectedZone ? 0.45f : 0.3f);
            mixed.a = 1f;
            return mixed;
        }

        // ---------------- Профиль деревни ----------------

        private void DrawVillageProfile(AuthoredVillage village)
        {
            EnsureProfiles();
            int profileIndex = Mathf.Max(0, System.Array.IndexOf(profileIds, village.ProfileId ?? string.Empty));
            string[] families =
            {
                GeneratedMapSite.FamilyAlongRoad, GeneratedMapSite.FamilyCrossing,
                GeneratedMapSite.FamilyCraft, GeneratedMapSite.FamilyScattered
            };
            string[] familyTitles = new string[families.Length];
            for (int i = 0; i < families.Length; i++)
                familyTitles[i] = GeneratedMapSite.FamilyTitle(families[i]);
            int familyIndex = Mathf.Max(0, System.Array.IndexOf(families, village.Family ?? string.Empty));
            EditorGUI.BeginChangeCheck();
            profileIndex = EditorGUILayout.Popup(new GUIContent("Профиль", "Профиль Базы поселений: услуги, торговцы, корчма, доска"), profileIndex, profileTitles);
            familyIndex = EditorGUILayout.Popup(new GUIContent("Планировка", "Как стоят дома в рисунке карты"), familyIndex, familyTitles);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(asset, "Редактор карты: профиль деревни");
                village.ProfileId = profileIndex > 0 ? profileIds[profileIndex] : string.Empty;
                village.Family = families[familyIndex];
                MarkChanged(true);
            }
        }

        private void EnsureProfiles()
        {
            if (profileIds != null)
                return;
            SettlementDatabaseRuntime.ApplyFromResources();
            List<string> ids = new List<string> { string.Empty };
            List<string> titles = new List<string> { "— по весам Базы поселений —" };
            foreach (SettlementProfileDefinition profile in SettlementCatalog.Current.Profiles)
                if (profile != null && !string.IsNullOrEmpty(profile.Id))
                {
                    ids.Add(profile.Id);
                    titles.Add(string.IsNullOrWhiteSpace(profile.Name) ? profile.Id : profile.Name);
                }
            profileIds = ids.ToArray();
            profileTitles = titles.ToArray();
        }
    }
}
